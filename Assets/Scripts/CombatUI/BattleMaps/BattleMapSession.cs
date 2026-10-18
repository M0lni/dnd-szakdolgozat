using System;
using UnityEngine;
public sealed class BattleMapSession : MonoBehaviour
{
    public MapManager mapManager;
    public TokenManager tokenManager;
    public string CopyName { get; private set; }
    public string OriginName { get; private set; }
    public string SuggestedCopyName { get; private set; }="Battle map";
    public event Action Changed;
    public event Action<string,bool> Message;
    public BattleMapStore Store=>store??(store=new BattleMapStore(Application.persistentDataPath));
    private BattleMapStore store;
    private MapManager subscribed;
    public bool Ready=>mapManager!=null&&mapManager.IsReady&&mapManager.CanEditMap&&mapManager.battleCopyMode&&isActiveAndEnabled;
    private void OnEnable()
    {
        if(mapManager==null)return;
        subscribed=mapManager;subscribed.BattleSaveRequested+=LegacySave;subscribed.BattleLoadRequested+=LoadOriginal;
    }
    private void OnDisable()
    {
        if(subscribed!=null){subscribed.BattleSaveRequested-=LegacySave;subscribed.BattleLoadRequested-=LoadOriginal;}
        subscribed=null;
    }
    private void LegacySave(string name)=>Save(name,false);
    public void LoadOriginal(string name)=>Load(name,false);
    public void LoadCopy(string name)=>Load(name,true);
    public void Load(string name,bool copy)
    {
        if(!Ready){Report("The battle map is not ready yet.",true);return;}
        try
        {
            var snapshot=Store.Load(name,copy,mapManager.cellBaseSize);
            string suggested=copy?name:BattleMapStore.SuggestedName(name);
            mapManager.ApplySnapshot(snapshot.Map,snapshot.CellSize,suggested);
            CopyName=copy?name:null;OriginName=copy?null:name;SuggestedCopyName=suggested;
            int returned=ReconcileTokens(snapshot.Map);
            Changed?.Invoke();
            Report("Loaded "+(copy?"battle copy: ":"working copy of: ")+name+". "+(returned>0?returned+" token(s) outside the new map returned to the roster. ":"")+
                "The original map is unchanged.",false);
        }
        catch(Exception error){Report("Unable to load map: "+error.Message,true);}
    }
    public void NewMap()
    {
        if(!Ready){Report("The battle map is not ready yet.",true);return;}
        try
        {
            var previous=mapManager.GetMapData();
            mapManager.NewMap();
            if(ReferenceEquals(previous,mapManager.GetMapData())){Report("Unable to create a new map. Check map size and cell size.",true);return;}
            // A fresh map must never retain the save target of a previously loaded battle copy.
            CopyName=null;OriginName=null;
            SuggestedCopyName=BattleMapStore.SuggestedName(mapManager.currentMapName);
            mapManager.currentMapName=SuggestedCopyName;
            if(mapManager.mapNameInput!=null)mapManager.mapNameInput.SetTextWithoutNotify(SuggestedCopyName);
            ReconcileTokens(mapManager.GetMapData());
            Changed?.Invoke();Report("New unsaved battle map: "+SuggestedCopyName+". Save creates a separate battle copy.",false);
        }
        catch(Exception error){Report("Unable to create a new battle map: "+error.Message,true);}
    }
    public void Save(string requestedName,bool saveAsNew)
    {
        if(!Ready){Report("The battle map is not ready yet.",true);return;}
        try
        {
            string name=string.IsNullOrWhiteSpace(requestedName)?SuggestedCopyName:requestedName.Trim();
            var snapshot=mapManager.CaptureSnapshot();
            if(!saveAsNew&&CopyName!=null&&string.Equals(name,CopyName,StringComparison.OrdinalIgnoreCase))Store.SaveExisting(CopyName,snapshot);
            else CopyName=Store.SaveNew(name,snapshot);
            SuggestedCopyName=CopyName;mapManager.currentMapName=CopyName;
            if(mapManager.mapNameInput!=null)mapManager.mapNameInput.SetTextWithoutNotify(CopyName);
            Changed?.Invoke();Report("Saved battle copy: "+CopyName+".json. The original map is unchanged.",false);
        }
        catch(Exception error){Report("Unable to save battle copy: "+error.Message,true);}
    }
    private int ReconcileTokens(MapData map)
    {
        if(tokenManager==null)return 0;
        tokenManager.SetPendingRosterPlacement(null);CharacterSelectionManager.Instance?.Deselect();
        int returned=0;
        if(tokenManager.tokenContainer==null)return returned;
        foreach(var token in tokenManager.tokenContainer.GetComponentsInChildren<CombatToken>(true))
        {
            if(!token.gameObject.activeSelf)continue;
            if(!map.ContainsCell(token.gridX,token.gridY))
            {tokenManager.RemoveTokenFromMap(token.characterId);returned++;}
            else {token.SetMapManager(mapManager);token.UpdateVisualPosition();}
        }
        return returned;
    }
    private void Report(string value,bool error)
    {Message?.Invoke(value,error);if(error)Debug.LogError("[BattleMaps] "+value,this);else Debug.Log("[BattleMaps] "+value,this);}
}
