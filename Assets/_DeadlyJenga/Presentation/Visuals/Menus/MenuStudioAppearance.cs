using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    public sealed class MenuStudioAppearance : MonoBehaviour
    {
        MenuStudioControl definition;
        Text label;
        Image face;
        RawImage picture;
        public void Clear()
        {
            definition = null; label = null;
            if (picture)
            {
                picture.gameObject.SetActive(false); picture.transform.SetParent(null);
                Destroy(picture.gameObject); picture = null;
            }
        }
        public void Initialize(MenuStudioControl control, Text text)
        {
            definition = control; label = text; face = GetComponent<Image>();
            if (control.picture)
            {
                if (!picture)
                {
                    var image = new GameObject("Authored picture", typeof(RectTransform), typeof(RawImage));
                    image.transform.SetParent(transform, false); picture = image.GetComponent<RawImage>(); picture.raycastTarget = false;
                }
                picture.gameObject.SetActive(true);
                float pictureSize = Mathf.Min(control.size.y - 16, control.size.x * .35f);
                picture.texture = control.picture; picture.rectTransform.anchoredPosition = new Vector2(-control.size.x * .5f + pictureSize * .5f + 8, 0);
                picture.rectTransform.sizeDelta = Vector2.one * pictureSize;
                label.rectTransform.anchoredPosition = new Vector2((pictureSize + 16) * .5f, 0);
                label.rectTransform.sizeDelta = new Vector2(Mathf.Max(16, control.size.x - pictureSize - 48), control.size.y - 12);
            }
            else if (picture) picture.gameObject.SetActive(false);
            if (MenuStudioControlRegistry.TryGet(control.kind, out var type)) type.decorate?.Invoke(control, (RectTransform)transform, text);
            ApplyState(false, false, true);
        }
        public void ApplyState(bool hovered, bool pressed, bool enabled)
        {
            if (definition == null || !face || !label) return;
            var color = !enabled ? definition.disabled : pressed ? definition.pressed : hovered ? definition.hover : definition.normal;
            face.color = color;
            label.color = color.grayscale > .58f ? new Color(.08f, .07f, .13f) : Color.white;
        }
    }

}
