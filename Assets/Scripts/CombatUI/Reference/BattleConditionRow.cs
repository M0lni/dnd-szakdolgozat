using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleConditionRow : MonoBehaviour
    {
        public TMP_Text nameText,metadataText;
        public Button button;
        private Action open;
        public void Bind(ConditionReferenceEntry entry,Action<ConditionReferenceEntry> onOpen)
        {
            if(nameText!=null){nameText.richText=false;nameText.text=entry.Name;}
            if(metadataText!=null){metadataText.richText=false;metadataText.text=BattleConditionData.CategoryLabel(entry.Category)+"  •  "+entry.Source+(entry.Page.HasValue?"  •  Page "+entry.Page.Value:"");}
            open=()=>onOpen?.Invoke(entry);
            if(button!=null){button.onClick.RemoveListener(Open);button.onClick.AddListener(Open);}
        }
        private void Open()=>open?.Invoke();
        private void OnDestroy(){if(button!=null)button.onClick.RemoveListener(Open);open=null;}
    }
}
