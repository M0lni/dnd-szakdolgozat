using System;
using System.Collections;
using System.Collections.Generic;
using DnD.Items;
using UnityEngine;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleConditionCatalog : MonoBehaviour
    {
        public event Action Loaded;
        public event Action<string> LoadFailed;
        public bool IsLoaded { get; private set; }
        public bool IsLoading { get; private set; }
        public IReadOnlyList<ConditionReferenceEntry> Entries { get; private set; } = new List<ConditionReferenceEntry>().AsReadOnly();
        public void Load()
        {
            if(IsLoaded){Loaded?.Invoke();return;}
            if(!IsLoading&&isActiveAndEnabled){IsLoading=true;StartCoroutine(Read());}
        }
        private IEnumerator Read()
        {
            string json=null,error=null;
            yield return ItemStreamingAssets.ReadText(BattleConditionData.RelativePath,text=>json=text,message=>error=message);
            List<ConditionReferenceEntry> parsed=null;
            if(error==null)
            {
                try{parsed=BattleConditionData.Parse(json??"");}
                catch(Exception exception){error=exception.Message;}
            }
            IsLoading=false;
            if(error!=null){LoadFailed?.Invoke(error);yield break;}
            Entries=parsed.AsReadOnly();IsLoaded=true;Loaded?.Invoke();
        }
        private void OnDisable(){StopAllCoroutines();IsLoading=false;}
    }
}
