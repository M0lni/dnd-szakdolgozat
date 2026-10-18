using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DnD.CombatUI.Details;
using Newtonsoft.Json.Linq;

namespace DnD.CombatUI.Reference
{
    public sealed class ActionReferenceBlock { public string Title, Body; }
    public sealed class ActionReferenceLink { public string Id, Name, Source; }
    public sealed class ActionReferenceEntry
    {
        public string Id, Name, Source, TimeText, Variant, VariantSource;
        public int? Page;
        public bool Optional;
        public readonly List<string> TimeKinds = new List<string>();
        public readonly List<ActionReferenceBlock> Blocks = new List<ActionReferenceBlock>();
        public readonly List<ActionReferenceLink> Related = new List<ActionReferenceLink>();
    }
    public static class BattleActionData
    {
        public const string RelativePath = "Data/Actions/actions.json";
        private static readonly HashSet<string> Sources = new HashSet<string>(new[]{"PHB","DMG","XGE"},StringComparer.Ordinal);
        private static readonly HashSet<string> Times = new HashSet<string>(new[]{"action","bonus","reaction","free","varies","description"},StringComparer.Ordinal);
        private static string Text(JToken value) => value?.Type == JTokenType.String ? (string)value : "";
        private static string Required(JObject item,string key)
        {
            string value=Text(item[key]);
            if(string.IsNullOrWhiteSpace(value)||value.Contains("{@")) throw new InvalidDataException("Invalid action text: "+key);
            return value;
        }
        public static List<ActionReferenceEntry> Parse(string json)
        {
            var root=JObject.Parse(json.TrimStart('\uFEFF'));
            if(root.Value<int?>("schemaVersion")!=1||Text(root["rules"])!="2014"||!(root["actions"] is JArray entries)||entries.Count==0)
                throw new InvalidDataException("Expected a non-empty schema 1 / 2014 action catalogue.");
            var result=new List<ActionReferenceEntry>();var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var token in entries)
            {
                if(!(token is JObject item))throw new InvalidDataException("Invalid action record.");
                var action=new ActionReferenceEntry{Id=Required(item,"id"),Name=Required(item,"name"),Source=Required(item,"source"),TimeText=Required(item,"timeText"),
                    Variant=Text(item["variant"]),VariantSource=Text(item["variantSource"]),Page=item.Value<int?>("page")};
                if(!Sources.Contains(action.Source)||!ids.Add(action.Id)||item["optional"]?.Type!=JTokenType.Boolean)
                    throw new InvalidDataException("Unsupported source, duplicate action ID or missing optional flag: "+action.Name);
                action.Optional=item.Value<bool>("optional");
                if(action.Optional&&string.IsNullOrWhiteSpace(action.Variant))throw new InvalidDataException("Missing variant label: "+action.Name);
                if(!(item["timeKinds"] is JArray kinds)||kinds.Count==0)throw new InvalidDataException("Missing timing: "+action.Name);
                foreach(var kind in kinds){string value=Text(kind);if(!Times.Contains(value))throw new InvalidDataException("Unknown action timing.");action.TimeKinds.Add(value);}
                if(!(item["blocks"] is JArray blocks)||blocks.Count==0)throw new InvalidDataException("Missing description: "+action.Name);
                foreach(var block in blocks)
                {
                    if(!(block is JObject entry))throw new InvalidDataException("Invalid action block.");
                    action.Blocks.Add(new ActionReferenceBlock{Title=Text(entry["title"]),Body=Required(entry,"body")});
                }
                if(!(item["related"] is JArray related))throw new InvalidDataException("Missing related-action list.");
                foreach(var link in related)
                {
                    if(!(link is JObject entry))throw new InvalidDataException("Invalid related action.");
                    action.Related.Add(new ActionReferenceLink{Id=Required(entry,"id"),Name=Required(entry,"name"),Source=Required(entry,"source")});
                }
                result.Add(action);
            }
            foreach(var action in result)
                foreach(var link in action.Related)
                    if(!result.Any(target=>target.Id==link.Id&&target.Name==link.Name&&target.Source==link.Source))
                        throw new InvalidDataException("Unresolved related action: "+link.Name);
            if(json.Contains("{@"))throw new InvalidDataException("Unresolved source markup.");
            return result.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static List<ActionReferenceEntry> Query(IEnumerable<ActionReferenceEntry> entries,string search,string time="",int rule=0,bool descending=false)
        {
            var words=(search??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            var query=entries.Where(e=>(string.IsNullOrEmpty(time)||e.TimeKinds.Contains(time))&&(rule==0||(rule==1?!e.Optional:e.Optional)));
            query=query.Where(e=>words.All(word=>(e.Name+" "+e.Source+" "+e.TimeText+" "+e.Variant+" "+string.Join(" ",e.Blocks.Select(b=>b.Title+" "+b.Body)))
                .IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0));
            return (descending?query.OrderByDescending(e=>e.Name,StringComparer.OrdinalIgnoreCase):query.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase)).ToList();
        }
        public static DetailDocument Document(ActionReferenceEntry action)
        {
            var doc=new DetailDocument{Name=action.Name,Subtitle=action.TimeText,Source=action.Source+(action.Page.HasValue?"  •  Page "+action.Page.Value:"")+"  •  2014 rules"};
            var info=doc.Section("At a glance");info.Add("Timing",action.TimeText);
            info.Add("Rules",action.Optional?"Optional / variant rule — "+action.Variant+(string.IsNullOrEmpty(action.VariantSource)?"":" ("+action.VariantSource+")"):"Standard rule");
            var description=doc.Section("Description");
            foreach(var block in action.Blocks)description.Add(block.Title,block.Body);
            if(action.Related.Count>0)doc.Section("Related actions").Add("",string.Join("\n",action.Related.Select(e=>e.Name+" ("+e.Source+")")));
            return doc;
        }
    }
}
