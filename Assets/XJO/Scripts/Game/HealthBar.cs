using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    public RectTransform fill;
    public Image fillImage;
    public Color full = new Color(0.3f, 0.9f, 0.35f);
    public Color half = new Color(1f, 0.8f, 0.2f);
    public Color low = new Color(1f, 0.3f, 0.25f);

    public void Show(int health, int maxHealth)
    {
        float fraction = Mathf.Clamp01((float)health / maxHealth);
        float width = ((RectTransform)transform).rect.width;
        fill.sizeDelta = new Vector2(width * fraction, 0f);

        if (fraction > 0.67f) fillImage.color = full;
        else if (fraction > 0.34f) fillImage.color = half;
        else fillImage.color = low;
    }
}
