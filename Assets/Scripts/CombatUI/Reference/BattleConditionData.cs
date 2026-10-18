using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DnD.CombatUI.Details;
using Newtonsoft.Json.Linq;
namespace DnD.CombatUI.Reference
{
    public sealed class ConditionReferenceBlock
    {
        public string Title,Body;
        public readonly List<string> Columns=new List<string>();
        public readonly List<string[]> Rows=new List<string[]>();
        public bool IsTable=>Columns.Count>0;
    }
    public sealed class ConditionReferenceLink { public string Id,Name,Category,Source; }
    public sealed class ConditionReferenceEntry
    {
        public string Id,Name,Category,Source;
        public int? Page;
        public readonly List<ConditionReferenceBlock> Blocks=new List<ConditionReferenceBlock>();
        public readonly List<ConditionReferenceLink> Related=new List<ConditionReferenceLink>();
    }
    public static class BattleConditionData
    {
        public const string RelativePath="Data/Conditions/conditionsdiseases.json";
        private static readonly HashSet<string> Sources=new HashSet<string>(new[]{"PHB","DMG","IDRotF","ToA","GoS","EGW","OoW","OotA","CM","WDMM","TftYP","VRGR"},StringComparer.Ordinal);
        public static string CategoryLabel(string key)=>key=="condition"?"Condition":key=="disease"?"Disease":key=="status"?"Other status":"";
        private static string Text(JToken value)=>value?.Type==JTokenType.String?(string)value:"";
        private static string Required(JObject item,string key)
        {string value=Text(item[key]);if(string.IsNullOrWhiteSpace(value)||value.Contains("{@"))throw new InvalidDataException("Invalid reference text: "+key);return value;}
        public static List<ConditionReferenceEntry> Parse(string json)
        {
            var root=JObject.Parse(json.TrimStart('\uFEFF'));
            if(root.Value<int?>("schemaVersion")!=1||Text(root["rules"])!="2014"||!(root["entries"] is JArray entries)||entries.Count==0)
                throw new InvalidDataException("Expected a non-empty schema 1 / 2014 conditions catalogue.");
            var result=new List<ConditionReferenceEntry>();var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var token in entries)
            {
                if(!(token is JObject item))throw new InvalidDataException("Invalid reference record.");
                var entry=new ConditionReferenceEntry{Id=Required(item,"id"),Name=Required(item,"name"),Category=Required(item,"category"),Source=Required(item,"source"),Page=item.Value<int?>("page")};
                if(!Sources.Contains(entry.Source)||CategoryLabel(entry.Category)==""||!ids.Add(entry.Id))throw new InvalidDataException("Unsupported source, category or duplicate ID: "+entry.Name);
                if(!(item["blocks"] is JArray blocks)||blocks.Count==0)throw new InvalidDataException("Missing description: "+entry.Name);
                foreach(var value in blocks)
                {
                    if(!(value is JObject block))throw new InvalidDataException("Invalid reference block.");
                    var parsed=new ConditionReferenceBlock{Title=Text(block["title"])};
                    if(block["columns"]!=null)
                    {
                        if(!(block["columns"] is JArray columns)||columns.Count!=2||!(block["rows"] is JArray rows)||rows.Count==0||block["body"]!=null)
                            throw new InvalidDataException("Invalid reference table: "+entry.Name);
                        foreach(var cell in columns){string text=Text(cell);if(string.IsNullOrWhiteSpace(text))throw new InvalidDataException("Empty table column.");parsed.Columns.Add(text);}
                        foreach(var row in rows)
                        {
                            if(!(row is JArray cells)||cells.Count!=2)throw new InvalidDataException("Invalid reference table row.");
                            var values=cells.Select(Text).ToArray();if(values.Any(string.IsNullOrWhiteSpace))throw new InvalidDataException("Empty table cell.");parsed.Rows.Add(values);
                        }
                    }
                    else parsed.Body=Required(block,"body");
                    entry.Blocks.Add(parsed);
                }
                if(!(item["related"] is JArray related))throw new InvalidDataException("Missing related references.");
                foreach(var value in related)
                {
                    if(!(value is JObject link))throw new InvalidDataException("Invalid related reference.");
                    entry.Related.Add(new ConditionReferenceLink{Id=Required(link,"id"),Name=Required(link,"name"),Category=Required(link,"category"),Source=Required(link,"source")});
                }
                result.Add(entry);
            }
            foreach(var entry in result)
                foreach(var link in entry.Related)
                    if(!result.Any(e=>e.Id==link.Id&&e.Name==link.Name&&e.Category==link.Category&&e.Source==link.Source))
                        throw new InvalidDataException("Unresolved related reference: "+link.Name);
            if(json.Contains("{@"))throw new InvalidDataException("Unresolved source markup.");
            return result.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ToList();
        }
        private static string BlockText(ConditionReferenceBlock b)=>b.Title+" "+b.Body+" "+string.Join(" ",b.Columns)+" "+string.Join(" ",b.Rows.SelectMany(row=>row));
        public static List<ConditionReferenceEntry> Query(IEnumerable<ConditionReferenceEntry> entries,string search,string category="",string source="",bool descending=false)
        {
            var words=(search??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            var query=entries.Where(e=>(string.IsNullOrEmpty(category)||e.Category==category)&&(string.IsNullOrEmpty(source)||e.Source==source));
            query=query.Where(e=>words.All(word=>(e.Name+" "+CategoryLabel(e.Category)+" "+e.Source+" "+string.Join(" ",e.Blocks.Select(BlockText)))
                .IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0));
            return (descending?query.OrderByDescending(e=>e.Name,StringComparer.OrdinalIgnoreCase):query.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase)).ToList();
        }
        public static DetailDocument Document(ConditionReferenceEntry entry)
        {
            var doc=new DetailDocument{Name=entry.Name,Subtitle=CategoryLabel(entry.Category),Source=entry.Source+(entry.Page.HasValue?"  •  Page "+entry.Page.Value:"")+"  •  2014 rules reference"};
            DetailSection description=null;bool afterTable=false;
            foreach(var block in entry.Blocks)
            {
                if(block.IsTable)
                {
                    var table=doc.Section(string.IsNullOrWhiteSpace(block.Title)?string.Join(" / ",block.Columns):block.Title);
                    foreach(var row in block.Rows)table.Add(block.Columns[0]+" "+row[0],row[1]);
                    description=null;afterTable=true;
                }
                else
                {
                    if(description==null)description=doc.Section(afterTable?"Additional rules":"Description");
                    description.Add(block.Title,block.Body);
                }
            }
            if(entry.Related.Count>0)doc.Section("Related conditions, diseases & statuses").Add("",string.Join("\n",entry.Related.Select(e=>e.Name+" — "+CategoryLabel(e.Category)+" ("+e.Source+")")));
            return doc;
        }
    }
}
