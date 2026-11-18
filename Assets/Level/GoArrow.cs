using UnityEngine;
using UnityEngine.UI;

// The flashing "GO >" text on the right side of the screen.
// You don't need to add this to anything. Just call:
//     GoArrow.Show("GO  >");
//     GoArrow.Hide();
// and it creates itself the first time it's needed.
public class GoArrow : MonoBehaviour
{
    private static GoArrow instance;    // the one GoArrow in the game

    private Text label;
    private bool showing = false;
    private float flashSpeed = 3f;      // flashes per second

    public static void Show(string message)
    {
        if (instance == null) CreateInstance();

        instance.label.text = message;
        instance.showing = true;

        // "STAGE CLEAR" goes in the middle, "GO" goes on the right.
        bool goMessage = message.StartsWith("GO");
        instance.label.alignment = goMessage ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
    }

    public static void Hide()
    {
        if (instance == null) return;
        instance.showing = false;
        instance.label.enabled = false;
    }

    void Update()
    {
        if (!showing) return;

        // Blink on and off.
        label.enabled = Mathf.Repeat(Time.time * flashSpeed, 1f) < 0.6f;
    }

    // Builds a Canvas with one big Text on it.
    static void CreateInstance()
    {
        GameObject canvasObject = new GameObject("GoArrow_Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 101;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);

        GameObject textObject = new GameObject("GoText");
        textObject.transform.SetParent(canvasObject.transform, false);

        Text text = textObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 72;
        text.fontStyle = FontStyle.Bold;
        text.color = new Color(1f, 0.85f, 0.1f);   // yellow
        text.raycastTarget = false;
        text.enabled = false;

        // Black outline so it's readable on any background.
        Outline outline = textObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(4, -4);

        // Stretch the text over the screen, with a margin on the right.
        RectTransform rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(40, 0);
        rect.offsetMax = new Vector2(-40, 0);

        instance = canvasObject.AddComponent<GoArrow>();
        instance.label = text;
    }
}
