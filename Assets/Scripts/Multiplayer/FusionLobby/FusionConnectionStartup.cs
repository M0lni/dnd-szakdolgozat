using System;
using System.Threading;
using System.Threading.Tasks;
using Fusion;

namespace DnD.Multiplayer
{
    public enum FusionStartupOutcome { Completed, Rejected, TimedOut }

    public static class FusionConnectionStartup
    {
        public static async Task<FusionStartupOutcome> WaitForStartup(Task operation, Task<string> rejection, int milliseconds)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (rejection == null) throw new ArgumentNullException(nameof(rejection));
            if (milliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            using (var timer = new CancellationTokenSource())
            {
                var deadline = Task.Delay(milliseconds, timer.Token);
                var completed = await Task.WhenAny(operation, rejection, deadline);
                timer.Cancel();
                // A rejection wins even if the SDK task completed in the same tick.
                // Do not wait for StartGame to finish acknowledging the failure.
                if (rejection.IsCompleted) return FusionStartupOutcome.Rejected;
                if (completed != operation) return FusionStartupOutcome.TimedOut;
                await operation;
                return FusionStartupOutcome.Completed;
            }
        }

        // A late client's BattleScene can run Start before StartGame's task has
        // returned. The SDK's established host connection is sufficient here;
        // Busy still blocks menu actions until the startup operation completes.
        public static bool CanUseConnection(bool running, bool established, bool starting,
            bool clientConnected, bool closing, bool startupFailed)
        {
            return running && !closing && !startupFailed && (established || starting && clientConnected);
        }

        // A failed SDK task must not hold the menu in Busy forever. This helper
        // observes completed faults; callers observe late faults after a timeout.
        public static async Task<bool> CompletedWithin(Task operation, int milliseconds)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (milliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            using (var timer = new CancellationTokenSource())
            {
                var delay = Task.Delay(milliseconds, timer.Token);
                if (await Task.WhenAny(operation, delay) != operation) return false;
                timer.Cancel();
                await operation;
                return true;
            }
        }

        public static string Failure(ShutdownReason reason)
        {
            switch (reason)
            {
                case ShutdownReason.GameClosed:
                    return "This room is closed. Ask the DM to allow joining, then try again.";
                case ShutdownReason.GameNotFound:
                    return "Room not found. Check the join code and region, then try again.";
                case ShutdownReason.GameIsFull:
                    return "The room is full. Wait for a player slot, then try again.";
                case ShutdownReason.ConnectionRefused:
                    return "The host rejected the connection. Check the password and available player slots, then try again.";
                case ShutdownReason.ConnectionTimeout:
                case ShutdownReason.OperationTimeout:
                case ShutdownReason.PhotonCloudTimeout:
                case ShutdownReason.OperationCanceled:
                    return "Connection timed out or was interrupted. Check your connection and try again.";
                case ShutdownReason.MaxCcuReached:
                    return "The application's simultaneous player limit has been reached. Please try again later.";
                default:
                    return "Connection failed (" + reason + "). Check the join code, password and connection, then try again.";
            }
        }
    }
}
