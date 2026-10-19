using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using Fusion.Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DnD.Multiplayer
{
    // Connection, lobby and shared scene loading. Battle characters use a separate reliable data channel.
    public sealed class DnDFusionSession : MonoBehaviour, INetworkRunnerCallbacks
    {
        [Serializable]
        public sealed class LobbyPlayer
        {
            public int id;
            public string name;
            public bool host;
            public bool ready;
            [NonSerialized] public bool awaitingName;
        }

        private sealed class Admission
        {
            public string name = "Player";
            public string proof;
            public string resumeKey;
        }

        [Serializable]
        private sealed class LobbyMessage
        {
            public string kind;
            public string name;
            public bool ready;
            public bool battle;
            public LobbyPlayer[] players;
        }

        private static DnDFusionSession instance;
        public static DnDFusionSession Instance
        {
            get
            {
                if (instance == null)
                    instance = new GameObject("DnDFusionSession").AddComponent<DnDFusionSession>();
                return instance;
            }
        }

        public static DnDFusionSession Current => instance;
        public NetworkRunner Runner => runner;
        public const int BattleDataChannel = 0x444E4442;
        public const int MaximumBattleDataBytes = 2 * 1024 * 1024;
        public event Action<PlayerRef, byte[]> BattleDataReceived;
        public const int TokenDataChannel = 0x444E4454;
        public const int MaximumTokenDataBytes = 768 * 1024;
        public event Action<PlayerRef, byte[]> TokenDataReceived;
        public const int ImageDataChannel = 0x444E4449;
        public const int MaximumImageDataBytes = 320 * 1024 + 65;
        public event Action<PlayerRef, byte[]> ImageDataReceived;
        public const int MapDataChannel = 0x444E444D;
        public const int MaximumMapDataBytes = 24 * 1024 + 81;
        public event Action<PlayerRef, byte[]> MapDataReceived;
        public const int CombatDataChannel = 0x444E4443;
        public const int MaximumCombatDataBytes = 64 * 1024;
        public event Action<PlayerRef, byte[]> CombatDataReceived;
        public const int DiceDataChannel = 0x444E4444;
        public const int MaximumDiceDataBytes = 64 * 1024;
        public event Action<PlayerRef, byte[]> DiceDataReceived;
        public event Action Changed;
        public string Status { get; private set; } = "";
        public string JoinCode { get; private set; } = "";
        public bool IsHost => runner != null && runner.IsRunning && runner.IsServer;
        public bool Connected => runner != null && FusionConnectionStartup.CanUseConnection(
            runner.IsRunning, connected, starting, runner.IsConnectedToServer, ReturningToMenu, startupFailure != null);
        public bool Busy => starting || sceneLoading || ReturningToMenu;
        public bool ConnectionAttemptInProgress => starting;
        public bool CanCancelConnection => starting && !returnAfterStart && !leaving;
        public bool ReturningToMenu => leaving || shutdownPending || returnAfterStart;
        public bool ExitRequested => exitState.Requested;
        public bool InBattle => battle;
        public bool PasswordProtected { get; private set; }
        public int LocalPlayerId => runner != null && runner.IsRunning ? runner.LocalPlayer.PlayerId : -1;
        public IReadOnlyList<LobbyPlayer> Players => players;
        public bool CanStartBattle => Connected && IsHost && !Busy && !battle &&
            players.Count > 0 && players.All(p => p.ready) &&
            SceneManager.GetActiveScene().path == Settings.roomScenePath;
        public DnDFusionSettings Settings { get; private set; }

        private NetworkRunner runner;
        private readonly Dictionary<PlayerRef, LobbyPlayer> roster = new Dictionary<PlayerRef, LobbyPlayer>();
        private readonly Dictionary<PlayerRef, float> nextMessage = new Dictionary<PlayerRef, float>();
        private readonly List<LobbyPlayer> players = new List<LobbyPlayer>();
        private CancellationTokenSource startupCancellation;
        private bool connected, starting, leaving, sceneLoading, battle, shutdownPending, returnAfterStart;
        private string localName, admissionProof;
        private int sequence;
        private float nextLocalRequest;
        private bool hosting;
        private Task leaveTask;
        private readonly FusionSessionExitState exitState = new FusionSessionExitState();
        private string startupFailure;
        private TaskCompletionSource<string> startupRejection;
        private float nextRosterRequest;
        private FusionReconnectCredentials localResume;
        private FusionReconnectRegistry resumeRegistry;

        public IReadOnlyList<string> LocalImportedCharacterIds => localResume == null ? Array.Empty<string>() : localResume.CharacterIds;
        public void RememberLocalCharacter(string id)
        {
            if (!Connected || localResume == null) throw new InvalidOperationException("Reconnect identity is not ready.");
            localResume.RememberImported(id);
        }
        public string ParticipantIdentity(int playerId) => IsHost ? resumeRegistry?.IdentityForPlayer(playerId) : null;
        public int ActivePlayerForIdentity(string identity) => IsHost && resumeRegistry != null ? resumeRegistry.ActivePlayerForIdentity(identity) : -1;
        public int ConnectionEpoch(int playerId) => IsHost && resumeRegistry != null ? resumeRegistry.ConnectionEpoch(playerId) : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { instance = null; }

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            Settings = Resources.Load<DnDFusionSettings>(DnDFusionSettings.ResourceName);
            SceneManager.sceneLoaded += MenuSceneLoaded;
        }

        private void MenuSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Settings != null && scene.path == Settings.battleScenePath && (starting || Connected) && !ReturningToMenu)
            {
                battle = true;
                NotifyChanged();
                return;
            }
            // A direct SceneManager call in a legacy/custom button must not leave
            // a live runner behind a menu whose Host/Join actions are then blocked.
            if (Settings == null || starting || ReturningToMenu || !Connected) return;
            if (scene.path != Settings.lobbyScenePath && scene.path != Settings.joinScenePath) return;
            Debug.LogWarning("[DnD Fusion] A menu was opened outside the session exit flow. Closing the previous room.", this);
            _ = LeaveAsync();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= MenuSceneLoaded;
            if (instance == this) instance = null;
        }

        private void Update()
        {
            if (shutdownPending && !starting && !leaving)
            {
                shutdownPending = false;
                _ = LeaveAsync(false);
                return;
            }
            if (Connected && !IsHost && Time.unscaledTime >= nextRosterRequest &&
                (!players.Any(p => p.id == LocalPlayerId) ||
                 Settings != null && SceneManager.GetActiveScene().path == Settings.battleScenePath && !battle))
            {
                nextRosterRequest = Time.unscaledTime + 3;
                SendToHost(new LobbyMessage { kind = "hello", name = localName });
            }
        }

        private void NotifyChanged()
        {
            var handlers = Changed;
            if (handlers == null) return;
            foreach (Action handler in handlers.GetInvocationList())
                try { handler(); }
                catch (Exception error) { Debug.LogWarning("[DnD Fusion] Session listener failed: " + error, this); }
        }

        public void SetStatus(string text)
        {
            Status = text;
            if (!string.IsNullOrEmpty(text)) Debug.Log("[DnD Fusion] Status: " + text, this);
            NotifyChanged();
        }

        public Task HostAsync(string playerName, string password) => BeginAsync(true, playerName, "", password);
        public Task JoinAsync(string playerName, string code, string password) => BeginAsync(false, playerName, code, password);

        public static NetworkProjectConfig CreateSessionConfig(NetworkProjectConfig source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            // Do not mutate the shared project asset or share its nested config objects.
            var copy = NetworkProjectConfig.Deserialize(NetworkProjectConfig.Serialize(source));
            copy.Network.ReliableDataTransferModes = NetworkConfiguration.ReliableDataTransfers.ClientToServer;
            return copy;
        }

        private async Task BeginAsync(bool host, string playerName, string code, string password)
        {
            if (starting || leaving || shutdownPending || returnAfterStart || Connected)
            {
                SetStatus(starting ? "A connection attempt is already in progress." :
                    leaving || shutdownPending || returnAfterStart ? "Leaving the session. Please wait." : "You are already connected to a room.");
                return;
            }
            if (Settings == null)
            { SetStatus("Multiplayer settings are unavailable."); return; }
            playerName = (playerName ?? "").Trim();
            password = password ?? "";
            code = (code ?? "").Trim().ToUpperInvariant();
            if (playerName.Length == 0 || playerName.Length > 32 || playerName.Any(char.IsControl))
            { SetStatus("Player name must be 1–32 characters long."); return; }
            if (password.Length > 64) { SetStatus("Password must be no longer than 64 characters."); return; }
            if (!host && (code.Length < 6 || code.Length > 20 || code.Any(c => !IsCodeCharacter(c))))
            { SetStatus("Join code must contain 6–20 letters or digits."); return; }
            int roomIndex = SceneUtility.GetBuildIndexByScenePath(Settings.roomScenePath);
            if (roomIndex < 0)
            { SetStatus("The lobby room is missing from the active build scene list."); return; }
            if (SceneUtility.GetBuildIndexByScenePath(Settings.lobbyScenePath) < 0)
            { SetStatus("The Lobby scene is missing from the active build scene list."); return; }
            if (SceneUtility.GetBuildIndexByScenePath(Settings.battleScenePath) < 0)
            { SetStatus("BattleScene is missing from the active build scene list."); return; }

            starting = true;
            // Capture a fresh signal per attempt. SDK callbacks complete this signal;
            // continuations run after the callback, outside the simulation tick.
            var rejection = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            startupRejection = rejection;
            hosting = host; exitState.Reset();
            startupFailure = null; nextRosterRequest = 0;
            returnAfterStart = false;
            shutdownPending = false;
            sceneLoading = battle = connected = false;
            roster.Clear(); players.Clear(); nextMessage.Clear();
            localResume = null; resumeRegistry = null;
            localName = playerName;
            JoinCode = host ? CreateCode() : code;
            PasswordProtected = password.Length > 0;
            admissionProof = PasswordProtected ? PasswordProof(JoinCode, password) : "";
            PlayerPrefs.SetString("DnD.Fusion.PlayerName", localName);
            startupCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            SetStatus(host ? "Creating room…" : "Joining room…");
            Task startupOperation = null;
            try
            {
                await CleanupRunnerAsync();
                startupCancellation.Token.ThrowIfCancellationRequested();
                var settings = PhotonAppSettings.Global.AppSettings.GetCopy();
                if (string.IsNullOrWhiteSpace(settings.AppIdFusion))
                    throw new InvalidOperationException("Fusion App ID is missing from PhotonAppSettings.");
                // Character state is accepted from the host connection, never another client.
                // Fusion 2.1.3 reports the recipient's LocalPlayer for reliable data on clients,
                // so the callback PlayerRef cannot authenticate a server-to-client payload.
                // Disable the SDK's client-to-client forwarding on a per-runner config copy.
                var networkConfig = CreateSessionConfig(NetworkProjectConfig.Global);
                settings.FixedRegion = Settings.region.Trim().ToLowerInvariant();
                settings.AppVersion = Settings.appVersion;
                localResume = FusionReconnectCredentials.Open(Application.persistentDataPath, FusionReconnectCredentials.LocalScope,
                    settings.AppIdFusion, settings.FixedRegion, settings.AppVersion, JoinCode);
                if (host) resumeRegistry = new FusionReconnectRegistry();
                Application.runInBackground = true;
                var runnerObject = new GameObject("DnDFusionRunner");
                DontDestroyOnLoad(runnerObject);
                runner = runnerObject.AddComponent<NetworkRunner>();
                runner.ProvideInput = false;
                var scenes = runnerObject.AddComponent<NetworkSceneManagerDefault>();
                runner.AddCallbacks(this);
                NetworkSceneInfo? initialScene = null;
                if (host)
                {
                    var info = new NetworkSceneInfo();
                    info.AddSceneRef(SceneRef.FromIndex(roomIndex), LoadSceneMode.Single);
                    initialScene = info;
                }
                byte[] token = FusionAdmissionToken.Encode(localResume.Secret, admissionProof);
                var startTask = runner.StartGame(new StartGameArgs
                {
                    Config = networkConfig,
                    GameMode = host ? GameMode.Host : GameMode.Client,
                    SessionName = JoinCode,
                    CustomPhotonAppSettings = settings,
                    EnableClientSessionCreation = false,
                    PlayerCount = Mathf.Clamp(Settings.maxPlayers, 2, 32),
                    IsVisible = false,
                    IsOpen = true,
                    ConnectionToken = token,
                    SceneManager = scenes,
                    Scene = initialScene,
                    StartGameCancellationToken = startupCancellation.Token
                });
                startupOperation = startTask;
                var outcome = await FusionConnectionStartup.WaitForStartup(startTask, rejection.Task, 45000);
                if (outcome == FusionStartupOutcome.Rejected)
                    throw new InvalidOperationException(await rejection.Task);
                if (outcome == FusionStartupOutcome.TimedOut)
                {
                    CancelStartup();
                    throw new TimeoutException("Connection timed out. Check your connection and try again.");
                }
                var result = await startTask;
                if (!result.Ok)
                    throw new InvalidOperationException(FusionConnectionStartup.Failure(result.ShutdownReason));
                if (startupFailure != null) throw new InvalidOperationException(startupFailure);
                if (returnAfterStart || shutdownPending) return;
                connected = true;
                if (host)
                {
                    EnsureHostRow();
                    BroadcastRoster();
                }
                else SendToHost(new LobbyMessage { kind = "hello", name = localName });
                SetStatus(battle ? "Connected to the battle. Synchronizing…" : "Connected to the lobby.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DnD Fusion] Connection attempt failed: " + ex.Message, this);
                connected = false;
                // Retire this runner before releasing the form. Its pending SDK
                // operation and cloud disconnect cannot hold the next attempt busy.
                if (startupOperation != null) _ = ObserveLateTask(startupOperation);
                RetireFailedRunner();
                CancelStartup();
                shutdownPending = sceneLoading = battle = PasswordProtected = false;
                roster.Clear(); players.Clear(); nextMessage.Clear();
                JoinCode = ""; admissionProof = ""; startupFailure = null;
                localResume = null; resumeRegistry = null;
                exitState.Reset();
                string failure = returnAfterStart ? "Connection attempt canceled." :
                    ex is OperationCanceledException ? "Connection timed out or was interrupted. Please try again." : ex.Message;
                SetStatus(failure);
                if (!returnAfterStart) await RestoreConnectionMenuAsync(host);
            }
            finally
            {
                startupRejection = null;
                starting = false;
                sceneLoading = false;
                startupCancellation?.Dispose(); startupCancellation = null;
                NotifyChanged();
                if (returnAfterStart) await LeaveAsync();
            }
        }

        public Task LeaveAsync(bool userInitiated = true)
        {
            if (leaveTask != null && !leaveTask.IsCompleted) return leaveTask;
            if (starting)
            {
                returnAfterStart = true;
                startupRejection?.TrySetResult("Connection attempt canceled.");
                CancelStartup();
                SetStatus("Canceling connection…");
                return Task.CompletedTask;
            }
            // Store the shared task before raising any UI event, which may re-enter Leave.
            var completion = new TaskCompletionSource<bool>();
            leaveTask = completion.Task;
            _ = LeaveCoreAsync(userInitiated, completion);
            return completion.Task;
        }
        private async Task LeaveCoreAsync(bool userInitiated, TaskCompletionSource<bool> completion)
        {
            leaving = true; connected = false;
            exitState.Request(FusionSessionExitState.Voluntary(hosting, returnAfterStart));
            SetStatus(userInitiated ? "Leaving room…" : exitState.Message);
            try
            {
                await CleanupRunnerAsync();
                roster.Clear(); players.Clear(); nextMessage.Clear();
                JoinCode = ""; admissionProof = "";
                localResume = null; resumeRegistry = null;
                battle = sceneLoading = shutdownPending = PasswordProtected = false;
                returnAfterStart = false;
                // Set the final reason BEFORE the menu's OnEnable reads it.
                Status = exitState.Message;
                if (Settings == null || SceneUtility.GetBuildIndexByScenePath(Settings.lobbyScenePath) < 0)
                    throw new InvalidOperationException("The Lobby scene is missing from the active build scene list.");
                if (SceneManager.GetActiveScene().path != Settings.lobbyScenePath)
                {
                    var operation = SceneManager.LoadSceneAsync(Settings.lobbyScenePath, LoadSceneMode.Single);
                    if (operation == null) throw new InvalidOperationException("The Lobby scene could not be opened.");
                    while (!operation.isDone) await Task.Yield();
                }
            }
            catch (Exception ex)
            {
                shutdownPending = false; returnAfterStart = false;
                Status = "Unable to open the lobby menu. Try Return to lobby again.";
                Debug.LogWarning("[DnD Fusion] Lobby return failed: " + ex, this);
            }
            finally
            {
                leaving = false; NotifyChanged(); completion.TrySetResult(true);
            }
        }
        private void QueueDisconnect(string message)
        {
            if (leaving || returnAfterStart || !exitState.Request(message)) return;
            connected = false; shutdownPending = true;
            SetStatus(exitState.Message);
        }

        private Task CleanupRunnerAsync()
        {
            var old = runner;
            runner = null; // Old callbacks must never affect a later connection.
            return ShutdownRunnerAsync(old);
        }

        private void RetireFailedRunner()
        {
            var old = runner;
            runner = null;
            // ShutdownRunnerAsync only touches its captured old runner, never
            // the session flags or a subsequently created runner.
            _ = ShutdownRunnerAsync(old);
        }

        private void CancelStartup()
        {
            // An SDK cancellation callback must not skip the form's state reset.
            try { startupCancellation?.Cancel(); }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] Startup cancellation callback failed: " + error.Message, this); }
        }

        private async Task ShutdownRunnerAsync(NetworkRunner old)
        {
            if (old == null) return;
            try
            {
                old.RemoveCallbacks(this);
                var shutdown = old.Shutdown(destroyGameObject: false);
                if (!await FusionConnectionStartup.CompletedWithin(shutdown, 8000))
                {
                    Debug.LogWarning("[DnD Fusion] Runner shutdown timed out. Discarding the old runner so another connection can be attempted.", this);
                    _ = ObserveLateTask(shutdown);
                }
            }
            catch (Exception ex) { Debug.LogWarning("Fusion shutdown: " + ex.Message); }
            finally { if (old != null) Destroy(old.gameObject); }
        }

        private static async Task ObserveLateTask(Task operation)
        {
            try { await operation; }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] Discarded connection task finished: " + error.Message); }
        }

        private async Task RestoreConnectionMenuAsync(bool host)
        {
            if (Settings == null) return;
            string path = host ? Settings.lobbyScenePath : Settings.joinScenePath;
            if (SceneUtility.GetBuildIndexByScenePath(path) < 0) path = Settings.lobbyScenePath;
            if (SceneManager.GetActiveScene().path == path) return;
            try
            {
                var load = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
                if (load == null) throw new InvalidOperationException("The connection menu could not be opened.");
                while (!load.isDone) await Task.Yield();
            }
            catch (Exception error)
            {
                Debug.LogWarning("[DnD Fusion] Connection menu recovery failed: " + error.Message, this);
                SetStatus("Unable to open the connection menu. Use Back to return to the lobby.");
            }
        }

        private void StartupFailed(string message)
        {
            // Failed admission is a retryable attempt, not an active-room exit.
            // Do not latch exitState or queue Leave while StartGame is completing.
            if (startupFailure == null) startupFailure = message;
            connected = false;
            startupRejection?.TrySetResult(startupFailure);
            SetStatus(startupFailure);
        }

        public void ToggleReady()
        {
            if (!Connected || Busy || battle || Time.unscaledTime < nextLocalRequest) return;
            var local = players.Find(p => p.id == LocalPlayerId);
            if (local == null || local.host) return;
            nextLocalRequest = Time.unscaledTime + 0.3f;
            SendToHost(new LobbyMessage { kind = "ready", ready = !local.ready });
        }

        public void Kick(int playerId)
        {
            if (!IsHost || Busy || battle) return;
            foreach (var pair in roster)
                if (pair.Value.id == playerId && !pair.Value.host)
                { runner.Disconnect(pair.Key); return; }
        }

        public void StartBattle()
        {
            if (!CanStartBattle) { SetStatus("Only the DM can start the battle once all players are ready."); return; }
            int index = SceneUtility.GetBuildIndexByScenePath(Settings.battleScenePath);
            if (index < 0) { SetStatus("BattleScene is missing from the active build scene list."); return; }
            battle = true;
            runner.SessionInfo.IsOpen = true;
            BroadcastRoster();
            sceneLoading = true;
            SetStatus("Loading battle…");
            try { runner.LoadScene(SceneRef.FromIndex(index), LoadSceneMode.Single); }
            catch (Exception ex)
            {
                battle = sceneLoading = false;
                runner.SessionInfo.IsOpen = true;
                BroadcastRoster();
                SetStatus("Failed to load the scene: " + ex.Message);
            }
        }

        private void EnsureHostRow()
        {
            resumeRegistry.RegisterHost(runner.LocalPlayer.PlayerId);
            roster[runner.LocalPlayer] = new LobbyPlayer
                { id = runner.LocalPlayer.PlayerId, name = localName, host = true, ready = true };
        }

        private void RefreshPlayers()
        {
            players.Clear();
            players.AddRange(roster.Values.OrderByDescending(p => p.host).ThenBy(p => p.id));
        }

        private void BroadcastRoster()
        {
            if (runner == null || !runner.IsServer || !runner.IsRunning) return;
            RefreshPlayers();
            var message = new LobbyMessage { kind = "roster", battle = battle, players = players.ToArray() };
            foreach (var player in runner.ActivePlayers)
                if (player != runner.LocalPlayer)
                    try { SendToPlayer(player, message); }
                    catch (Exception error) { Debug.LogWarning("[DnD Fusion] Participant list will retry on request: " + error.Message, this); }
            NotifyChanged();
        }

        private ReliableKey NextKey() => ReliableKey.FromInts(0x444E444C, ++sequence, 0, 0);
        private void SendToHost(LobbyMessage message)
        {
            if (runner != null && runner.IsRunning)
                runner.SendReliableDataToServer(NextKey(), Encoding.UTF8.GetBytes(JsonUtility.ToJson(message)));
        }
        private void SendToPlayer(PlayerRef player, LobbyMessage message)
        {
            runner.SendReliableDataToPlayer(player, NextKey(), Encoding.UTF8.GetBytes(JsonUtility.ToJson(message)));
        }

        public void SendBattleDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumBattleDataBytes)
                throw new InvalidOperationException("The shared character message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(BattleDataChannel, ++sequence, 0, 0), data);
        }
        public void SendBattleDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumBattleDataBytes)
                throw new InvalidOperationException("The shared character message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(BattleDataChannel, ++sequence, 0, 0), data);
        }

        public void SendTokenDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumTokenDataBytes)
                throw new InvalidOperationException("The token message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(TokenDataChannel, ++sequence, 0, 0), data);
        }
        public void SendTokenDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumTokenDataBytes)
                throw new InvalidOperationException("The token message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(TokenDataChannel, ++sequence, 0, 0), data);
        }

        public void SendImageDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumImageDataBytes)
                throw new InvalidOperationException("The image message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(ImageDataChannel, ++sequence, 0, 0), data);
        }
        public void SendImageDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumImageDataBytes)
                throw new InvalidOperationException("The image message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(ImageDataChannel, ++sequence, 0, 0), data);
        }

        public void SendMapDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumMapDataBytes)
                throw new InvalidOperationException("The map message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(MapDataChannel, ++sequence, 0, 0), data);
        }
        public void SendMapDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumMapDataBytes)
                throw new InvalidOperationException("The map message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(MapDataChannel, ++sequence, 0, 0), data);
        }

        public void SendCombatDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumCombatDataBytes)
                throw new InvalidOperationException("The combat message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(CombatDataChannel, ++sequence, 0, 0), data);
        }
        public void SendCombatDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumCombatDataBytes)
                throw new InvalidOperationException("The combat message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(CombatDataChannel, ++sequence, 0, 0), data);
        }
        public void SendDiceDataToHost(byte[] data)
        {
            if (!Connected || data == null || data.Length == 0 || data.Length > MaximumDiceDataBytes)
                throw new InvalidOperationException("The dice message cannot be sent.");
            runner.SendReliableDataToServer(ReliableKey.FromInts(DiceDataChannel, ++sequence, 0, 0), data);
        }
        public void SendDiceDataToPlayer(PlayerRef player, byte[] data)
        {
            if (!Connected || !IsHost || data == null || data.Length == 0 || data.Length > MaximumDiceDataBytes)
                throw new InvalidOperationException("The dice message cannot be sent.");
            runner.SendReliableDataToPlayer(player, ReliableKey.FromInts(DiceDataChannel, ++sequence, 0, 0), data);
        }
        public void OnReliableDataReceived(NetworkRunner source, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data)
        {
            if (source != runner || data.Length == 0) return;
            // Admission must be committed before any application channel is dispatched.
            if (source.IsServer && (resumeRegistry?.IdentityForPlayer(player.PlayerId) == null || !roster.ContainsKey(player))) return;
            key.GetInts(out int channel, out _, out _, out _);
            if (channel == DiceDataChannel)
            {
                if (data.Length <= MaximumDiceDataBytes) DiceDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel == CombatDataChannel)
            {
                if (data.Length <= MaximumCombatDataBytes) CombatDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel == MapDataChannel)
            {
                if (data.Length <= MaximumMapDataBytes) MapDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel == ImageDataChannel)
            {
                if (data.Length <= MaximumImageDataBytes) ImageDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel == TokenDataChannel)
            {
                if (data.Length <= MaximumTokenDataBytes) TokenDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel == BattleDataChannel)
            {
                if (data.Length <= MaximumBattleDataBytes) BattleDataReceived?.Invoke(player, data.ToArray());
                return;
            }
            if (channel != 0x444E444C || data.Length > 16384) return;
            LobbyMessage message;
            try { message = JsonUtility.FromJson<LobbyMessage>(Encoding.UTF8.GetString(data.ToArray())); }
            catch { return; }
            if (message == null) return;
            if (source.IsServer)
            {
                if (!roster.TryGetValue(player, out var row) || row.host) return;
                if (message.kind == "hello")
                {
                    if (row.awaitingName)
                    {
                        string previousName = row.name;
                        if (!TrySetPlayerName(row, message.name))
                        {
                            Debug.LogWarning("[DnD Fusion] Player disconnected: invalid display name.", this);
                            source.Disconnect(player); return;
                        }
                        row.awaitingName = false;
                        if (!string.Equals(previousName, row.name, StringComparison.Ordinal))
                        { BroadcastRoster(); return; }
                    }
                    // This snapshot is also required by clients joining an active battle.
                    SendToPlayer(player, new LobbyMessage { kind = "roster", battle = battle, players = players.ToArray() });
                    return;
                }
                if (battle) return; // Ready is a waiting-room action only.
                if (nextMessage.TryGetValue(player, out float next) && Time.unscaledTime < next) return;
                if (message.kind == "ready")
                { nextMessage[player] = Time.unscaledTime + 0.2f; row.ready = message.ready; }
                else return;
                BroadcastRoster(); // Snapshot also supports a freshly loaded UI.
            }
            else if (message.kind == "roster" && message.players != null && message.players.Length <= 32)
            {
                players.Clear();
                players.AddRange(message.players.Where(p => p != null));
                battle = message.battle;
                NotifyChanged();
            }
        }

        public void OnConnectRequest(NetworkRunner source, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            if (source != runner)
            { RefuseJoin(request, "inactive runner"); return; }
            if (ReturningToMenu || exitState.Requested)
            { RefuseJoin(request, "room is closing"); return; }
            if (token == null || token.Length > FusionAdmissionToken.MaximumBytes)
            { RefuseJoin(request, "missing or oversized connection data"); return; }
            var admission = ReadAdmission(token, out string admissionError);
            if (admission == null)
            { RefuseJoin(request, admissionError); return; }
            if (!string.Equals(admission.proof ?? "", admissionProof, StringComparison.Ordinal))
            { RefuseJoin(request, "password verification failed (case and spaces are significant)"); return; }
            if (resumeRegistry == null)
            { RefuseJoin(request, "host admission state is not ready"); return; }
            if (!resumeRegistry.CanJoin(admission.resumeKey))
            { RefuseJoin(request, "reconnect identity is already connected or the participant history limit was reached"); return; }
            request.Accept();
            Debug.Log("[DnD Fusion] Join request accepted.", this);
        }

        // Admission reasons stay on the host; passwords, proofs and reconnect keys are never logged.
        private void RefuseJoin(NetworkRunnerCallbackArgs.ConnectRequest request, string reason)
        {
            Debug.LogWarning("[DnD Fusion] Join request refused: " + reason + ".", this);
            request.Refuse();
        }

        public void OnPlayerJoined(NetworkRunner source, PlayerRef player)
        {
            if (source != runner || !source.IsServer) return;
            if (player == source.LocalPlayer) EnsureHostRow();
            else
            {
                var admission = ReadAdmission(source.GetPlayerConnectionToken(player));
                if (admission == null || !string.Equals(admission.proof ?? "", admissionProof, StringComparison.Ordinal) ||
                    resumeRegistry == null || !resumeRegistry.Connect(admission.resumeKey, player.PlayerId))
                { source.Disconnect(player); return; }
                roster[player] = new LobbyPlayer { id = player.PlayerId, name = admission.name, awaitingName = true };
            }
            BroadcastRoster();
        }

        public void OnPlayerLeft(NetworkRunner source, PlayerRef player)
        {
            if (source != runner || !source.IsServer) return;
            resumeRegistry?.Disconnect(player.PlayerId);
            roster.Remove(player); nextMessage.Remove(player); BroadcastRoster();
        }

        private static Admission ReadAdmission(byte[] token)
        { return ReadAdmission(token, out _); }

        private static Admission ReadAdmission(byte[] token, out string error)
        {
            if (!FusionAdmissionToken.TryDecode(token, out string resumeKey, out string proof, out error)) return null;
            return new Admission { proof = proof, resumeKey = resumeKey };
        }

        // A reliable lobby message can rename only its authenticated sender's row.
        private static bool TrySetPlayerName(LobbyPlayer row, string requested)
        {
            string name = (requested ?? "").Trim();
            if (row == null || name.Length == 0 || name.Length > 32 || name.Any(char.IsControl)) return false;
            row.name = name;
            return true;
        }

        private static bool IsCodeCharacter(char value) => value >= 'A' && value <= 'Z' || value >= '0' && value <= '9';
        private static string CreateCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // Exactly 32 symbols.
            var bytes = new byte[10];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return new string(bytes.Select(b => alphabet[b % alphabet.Length]).ToArray());
        }
        private static string PasswordProof(string code, string password)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(code + ":" + password))).Replace("-", "");
        }

        public void OnShutdown(NetworkRunner source, ShutdownReason reason)
        {
            if (source != runner) return;
            Debug.LogWarning("[DnD Fusion] Runner shutdown: " + reason + ".", this);
            if (starting) { StartupFailed(FusionConnectionStartup.Failure(reason)); return; }
            QueueDisconnect(FusionSessionExitState.LostConnection(hosting));
        }
        public void OnSceneLoadStart(NetworkRunner source)
        { if (source == runner && !ReturningToMenu && !exitState.Requested) { sceneLoading = true; NotifyChanged(); } }
        public void OnSceneLoadDone(NetworkRunner source)
        {
            if (source != runner || ReturningToMenu || exitState.Requested) return;
            sceneLoading = false;
            SetStatus(battle ? "Battle loaded." : "Lobby loaded.");
        }
        public void OnConnectedToServer(NetworkRunner source) { }
        public void OnDisconnectedFromServer(NetworkRunner source, NetDisconnectReason reason)
        {
            if (source != runner || leaving || returnAfterStart) return;
            Debug.LogWarning("[DnD Fusion] Disconnected from server: " + reason + ".", this);
            if (starting) { StartupFailed("The connection was closed before joining finished. Check the room details and try again."); return; }
            QueueDisconnect(FusionSessionExitState.LostConnection(hosting));
        }
        public void OnConnectFailed(NetworkRunner source, NetAddress address, NetConnectFailedReason reason)
        {
            if (source == runner && starting && !returnAfterStart)
                StartupFailed("Unable to reach the room. Check the join code, password and connection, then try again.");
        }
        public void OnInput(NetworkRunner source, NetworkInput input) { }
        public void OnInputMissing(NetworkRunner source, PlayerRef player, NetworkInput input) { }
        public void OnHostMigration(NetworkRunner source, HostMigrationToken token)
        {
            if (source != runner) return;
            if (starting) { StartupFailed("The DM disconnected before joining finished. Please try again."); return; }
            QueueDisconnect("The DM disconnected. This room has ended.");
        }
        public void OnObjectEnterAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnObjectExitAOI(NetworkRunner source, NetworkObject obj, PlayerRef player) { }
        public void OnReliableDataProgress(NetworkRunner source, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSessionListUpdated(NetworkRunner source, List<SessionInfo> sessions) { }
        public void OnCustomAuthenticationResponse(NetworkRunner source, Dictionary<string, object> data) { }
        public void OnUserSimulationMessage(NetworkRunner source, SimulationMessagePtr message) { }
    }
}
