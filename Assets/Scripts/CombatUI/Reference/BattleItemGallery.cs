using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DnD.Items;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleItemGallery : MonoBehaviour
    {
        public GameObject section;
        public RawImage image;
        public AspectRatioFitter aspect;
        public TMP_Text captionText, counterText, statusText;
        public Button previousButton, nextButton;
        private List<ItemImageInfo> images = new List<ItemImageInfo>();
        private int index, version;
        private Texture2D ownedTexture;
        private bool wired;
        private void Awake() => Wire();
        private void Wire()
        {
            if(wired)return;wired=true;
            previousButton?.onClick.AddListener(Previous);nextButton?.onClick.AddListener(Next);
        }
        public void Show(IEnumerable<ItemImageInfo> values)
        {
            Wire();ClearTexture();images=values==null?new List<ItemImageInfo>():values.Where(value=>value!=null).ToList();index=0;
            if(section!=null){section.SetActive(images.Count>0);section.transform.SetAsLastSibling();}
            ShowCurrent();Canvas.ForceUpdateCanvases();
        }
        public void Hide()
        { ClearTexture();images.Clear();index=0;section?.SetActive(false); }
        private void Previous(){if(index>0){index--;ShowCurrent();}}
        private void Next(){if(index+1<images.Count){index++;ShowCurrent();}}
        private void ShowCurrent()
        {
            ClearTexture();
            if(previousButton!=null)previousButton.interactable=index>0;
            if(nextButton!=null)nextButton.interactable=index+1<images.Count;
            Set(counterText,images.Count==0?"":(index+1)+" / "+images.Count);
            if(images.Count==0){Set(captionText,"");Status("");return;}
            var current=images[index];
            Set(captionText,(current.Title??"")+(string.IsNullOrWhiteSpace(current.Credit)?"":"\nCredit: "+current.Credit));
            if(current.Kind!="internal"||string.IsNullOrWhiteSpace(current.Path)){Status("No local image available.");return;}
            Status("Loading image…");StartCoroutine(Load(current.Path,version));
        }
        private IEnumerator Load(string path,int request)
        {
            byte[] bytes=null;string error=null;
            yield return ItemStreamingAssets.ReadBytes(path,value=>bytes=value,value=>error=value);
            if(request!=version||!isActiveAndEnabled||section==null||!section.activeInHierarchy)yield break;
            if(error==null)ownedTexture=ItemImageDecoder.Decode(bytes,out error);
            if(error!=null||ownedTexture==null){Status("Unable to load this image.");yield break;}
            if(image!=null){image.texture=ownedTexture;image.enabled=true;}
            if(aspect!=null)aspect.aspectRatio=(float)ownedTexture.width/ownedTexture.height;
            Status("");
        }
        private void ClearTexture()
        {
            version++;StopAllCoroutines();
            if(image!=null){image.texture=null;image.enabled=false;}
            if(ownedTexture!=null)Destroy(ownedTexture);ownedTexture=null;
        }
        private void Status(string value){Set(statusText,value);if(statusText!=null)statusText.gameObject.SetActive(!string.IsNullOrEmpty(value));}
        private static void Set(TMP_Text field,string value){if(field!=null){field.richText=false;field.text=value;}}
        private void OnDisable()=>ClearTexture();
        private void OnDestroy()
        {ClearTexture();previousButton?.onClick.RemoveListener(Previous);nextButton?.onClick.RemoveListener(Next);}
    }
}
