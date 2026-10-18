using System;
using System.Collections;
using System.Collections.Generic;
using DnD.Items;
using UnityEngine;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleActionCatalog : MonoBehaviour
    {
        public event Action Loaded;
        public event Action<string> LoadFailed;
        public bool IsLoaded { get; private set; }
        public bool IsLoading { get; private set; }
        public IReadOnlyList<ActionReferenceEntry> Entries { get; private set; } = new List<ActionReferenceEntry>().AsReadOnly();
        public void Load()
        {
            if(IsLoaded){Loaded?.Invoke();return;}
            if(!IsLoading&&isActiveAndEnabled){IsLoading=true;StartCoroutine(Read());}
        }
        private IEnumerator Read()
        {
            string json=null,error=null;
            yield return ItemStreamingAssets.ReadText(BattleActionData.RelativePath,text=>json=text,message=>error=message);
            List<ActionReferenceEntry> parsed=null;
            if(error==null)
            {
                try{parsed=BattleActionData.Parse(json??"");}
                catch(Exception exception){error=exception.Message;}
            }
            IsLoading=false;
            if(error!=null){LoadFailed?.Invoke(error);yield break;}
            Entries=parsed.AsReadOnly();IsLoaded=true;Loaded?.Invoke();
        }
        private void OnDisable(){StopAllCoroutines();IsLoading=false;}
    }
}
