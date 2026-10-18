using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
// Scene-independent file operations. All writes are confined to Maps/BattleCopies.
public sealed class BattleMapSnapshot
{
    public readonly MapData Map;
    public readonly float CellSize;
    public readonly bool Migrated;
    public BattleMapSnapshot(MapData map,float cellSize,bool migrated){Map=map;CellSize=cellSize;Migrated=migrated;}
}
public sealed class BattleMapStore
{
    public string OriginalsFolder { get; }
    public string CopiesFolder { get; }
    public BattleMapStore(string persistentRoot)
    {
        if(string.IsNullOrWhiteSpace(persistentRoot))throw new ArgumentException("Missing persistent data root.");
        OriginalsFolder=Path.GetFullPath(Path.Combine(persistentRoot,"Maps"));
        CopiesFolder=Path.Combine(OriginalsFolder,"BattleCopies");
    }
    private static string Name(string value)
    {if(!MapPersistence.TryName(value,out string name,out string error))throw new ArgumentException(error);return name;}
    public static string SuggestedName(string source)
    {string name=Name(source);return name.Substring(0,Math.Min(name.Length,90))+" battle";}
    public List<string> List(bool copies)
    {
        string folder=copies?CopiesFolder:OriginalsFolder;
        if(!Directory.Exists(folder))return new List<string>();
        return Directory.GetFiles(folder).Where(p=>string.Equals(Path.GetExtension(p),".json",StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileNameWithoutExtension).Where(n=>MapPersistence.TryName(n,out _,out _))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToList();
    }
    private string ExistingPath(string value,bool copies)
    {
        string name=Name(value),folder=copies?CopiesFolder:OriginalsFolder;
        if(!Directory.Exists(folder))throw new FileNotFoundException("No maps are saved in this folder yet.");
        string path=Directory.GetFiles(folder).FirstOrDefault(p=>string.Equals(Path.GetFileName(p),name+".json",StringComparison.OrdinalIgnoreCase));
        if(path==null)throw new FileNotFoundException("The selected map no longer exists. Refresh the list.");
        return path;
    }
    public BattleMapSnapshot Load(string name,bool copies,float legacyCellSize)
    {
        var map=MapPersistence.Read(ExistingPath(name,copies),legacyCellSize,out float size,out bool migrated);
        return new BattleMapSnapshot(map,size,migrated);
    }
    private static BattleMapSnapshot Decode(MapSaveData snapshot)
    {
        var model=MapPersistence.Decode(snapshot,snapshot==null?64:snapshot.cellBaseSize,out float size,out bool migrated);
        return new BattleMapSnapshot(model,size,migrated);
    }
    public string SaveNew(string requestedName,MapSaveData snapshot)
    {
        string requested=Name(requestedName);var validated=Decode(snapshot);
        Directory.CreateDirectory(CopiesFolder);
        string temporary=Path.Combine(CopiesFolder,"."+Guid.NewGuid().ToString("N")+".pending");
        try
        {
            MapPersistence.WriteAtomic(temporary,validated.Map,validated.CellSize,false);
            var used=new HashSet<string>(List(true),StringComparer.OrdinalIgnoreCase);
            for(int suffix=1;suffix<=10000;suffix++)
            {
                string tail=suffix==1?"":" "+suffix;
                string candidate=requested.Substring(0,Math.Min(requested.Length,100-tail.Length))+tail;
                if(used.Contains(candidate))continue;
                string path=Path.Combine(CopiesFolder,candidate+".json");
                try{File.Move(temporary,path);return candidate;}
                catch(IOException){if(!File.Exists(path))throw;used.Add(candidate);}
            }
            throw new IOException("Too many maps use this name. Choose a different name.");
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public void SaveExisting(string copyName,MapSaveData snapshot)
    {
        string path=ExistingPath(copyName,true);var validated=Decode(snapshot);
        MapPersistence.WriteAtomic(path,validated.Map,validated.CellSize,false);
    }
}
