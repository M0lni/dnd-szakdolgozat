using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
// Creator files remain in Maps; battle copies in its subfolder are not listed.
public sealed class CreatorMapSnapshot
{
    public readonly MapData Map;
    public readonly float CellSize;
    public readonly bool Migrated;
    public CreatorMapSnapshot(MapData map,float cellSize,bool migrated){Map=map;CellSize=cellSize;Migrated=migrated;}
}
public sealed class CreatorMapStore
{
    public string Folder { get; }
    public CreatorMapStore(string persistentRoot)
    {
        if(string.IsNullOrWhiteSpace(persistentRoot))throw new ArgumentException("Missing persistent data root.");
        Folder=Path.GetFullPath(Path.Combine(persistentRoot,"Maps"));
    }
    private static string Name(string value)
    {if(!MapPersistence.TryName(value,out string name,out string error))throw new ArgumentException(error);return name;}
    public List<string> List()
    {
        string folder=Folder;
        if(!Directory.Exists(folder))return new List<string>();
        return Directory.GetFiles(folder).Where(p=>string.Equals(Path.GetExtension(p),".json",StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileNameWithoutExtension).Where(n=>MapPersistence.TryName(n,out _,out _))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToList();
    }
    private string ExistingPath(string value)
    {
        string name=Name(value),folder=Folder;
        if(!Directory.Exists(folder))throw new FileNotFoundException("No maps are saved in this folder yet.");
        string path=Directory.GetFiles(folder).FirstOrDefault(p=>string.Equals(Path.GetFileName(p),name+".json",StringComparison.OrdinalIgnoreCase));
        if(path==null)throw new FileNotFoundException("The selected map no longer exists. Refresh the list.");
        return path;
    }
    public CreatorMapSnapshot Load(string name,float legacyCellSize)
    {
        var map=MapPersistence.Read(ExistingPath(name),legacyCellSize,out float size,out bool migrated);
        return new CreatorMapSnapshot(map,size,migrated);
    }
    // Resolve only a validated creator-map filename; battle copies and shared images are separate.
    public void Delete(string name)
    {
        File.Delete(ExistingPath(name));
    }
    private static CreatorMapSnapshot Decode(MapSaveData snapshot)
    {
        var model=MapPersistence.Decode(snapshot,snapshot==null?64:snapshot.cellBaseSize,out float size,out bool migrated);
        return new CreatorMapSnapshot(model,size,migrated);
    }
    public string SaveNew(string requestedName,MapSaveData snapshot)
    {
        string requested=Name(requestedName);var validated=Decode(snapshot);
        Directory.CreateDirectory(Folder);
        string temporary=Path.Combine(Folder,"."+Guid.NewGuid().ToString("N")+".pending");
        try
        {
            MapPersistence.WriteAtomic(temporary,validated.Map,validated.CellSize,false);
            var used=new HashSet<string>(List(),StringComparer.OrdinalIgnoreCase);
            for(int suffix=1;suffix<=10000;suffix++)
            {
                string tail=suffix==1?"":" "+suffix;
                string candidate=requested.Substring(0,Math.Min(requested.Length,100-tail.Length))+tail;
                if(used.Contains(candidate))continue;
                string path=Path.Combine(Folder,candidate+".json");
                try{File.Move(temporary,path);return candidate;}
                catch(IOException){if(!File.Exists(path))throw;used.Add(candidate);}
            }
            throw new IOException("Too many maps use this name. Choose a different name.");
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public void SaveExisting(string mapName,MapSaveData snapshot)
    {
        string path=ExistingPath(mapName);var validated=Decode(snapshot);
        MapPersistence.Read(path,validated.CellSize,out _,out bool legacy);
        MapPersistence.WriteAtomic(path,validated.Map,validated.CellSize,legacy);
    }
}
