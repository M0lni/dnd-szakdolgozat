using UnityEngine;

public class ButtonHover : MonoBehaviour
{
    public Vector3 normalScale = Vector3.one;
    public Vector3 hoverScale = new Vector3(1.05f, 1.05f, 1f);

    public void OnHoverEnter()
    {
        transform.localScale = hoverScale;
    }

    public void OnHoverExit()
    {
        transform.localScale = normalScale;
    }
}