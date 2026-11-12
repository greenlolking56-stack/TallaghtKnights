using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Beat 'em up style health bar in the top-left corner. Builds its own Canvas at runtime,
/// so no scene setup is needed: PlayerController adds it automatically.
/// Red bar drops instantly, a pale "damage" bar drains after it, and the bar flashes on hits.
/// </summary>
public class PlayerHealthBar : MonoBehaviour
{
    [SerializeField] private PlayerController player;

    [Header("Layout")]
    [SerializeField] private Vector2 position = new Vector2(24f, -24f);   // from the top-left corner
    [SerializeField] private Vector2 size = new Vector2(320f, 22f);
    [SerializeField] private float border = 3f;

    [Header("Colours")]
    [SerializeField] private Color borderColor = new Color(0.05f, 0.05f, 0.08f, 1f);
    [SerializeField] private Color backColor = new Color(0.22f, 0.05f, 0.07f, 1f);
    [SerializeField] private Color damageColor = new Color(1f, 0.85f, 0.55f, 1f);
    [SerializeField] private Color fillColor = new Color(0.85f, 0.12f, 0.15f, 1f);
    [SerializeField] private Color lowHealthColor = new Color(1f, 0.35f, 0.1f, 1f);
    [Range(0f, 1f)] [SerializeField] private float lowHealthThreshold = 0.25f;

    [Header("Animation")]
    [SerializeField] private float damageDrainDelay = 0.4f;
    [SerializeField] private float damageDrainSpeed = 0.8f;   // fraction of the bar per second

    private RectTransform fillRect, damageRect, root;
    private Image fillImage;
    private float shown = 1f;        // pale damage bar value
    private float target = 1f;       // real health value
    private float drainTimer;
    private float flashTimer;

    private void Awake()
    {
        if (player == null) player = GetComponent<PlayerController>();
        if (player == null) player = FindFirstObjectByType<PlayerController>();
        BuildUI();
    }

    private void OnEnable()  { if (player != null) player.OnHealthChanged += HandleHealthChanged; }
    private void OnDisable() { if (player != null) player.OnHealthChanged -= HandleHealthChanged; }

    private void Start()
    {
        if (player != null) target = shown = (float)player.CurrentHealth / player.MaxHealth;
        Apply();
    }

    private void HandleHealthChanged(int current, int max)
    {
        float v = max > 0 ? (float)current / max : 0f;
        if (v < target) { drainTimer = damageDrainDelay; flashTimer = 0.15f; }
        else shown = Mathf.Max(shown, v); // healing: no damage trail
        target = v;
    }

    private void Update()
    {
        if (drainTimer > 0f) drainTimer -= Time.unscaledDeltaTime;
        else shown = Mathf.MoveTowards(shown, target, damageDrainSpeed * Time.unscaledDeltaTime);

        if (flashTimer > 0f) flashTimer -= Time.unscaledDeltaTime;
        Apply();
    }

    private void Apply()
    {
        if (fillRect == null) return;
        fillRect.anchorMax = new Vector2(target, 1f);
        damageRect.anchorMax = new Vector2(shown, 1f);

        Color c = target <= lowHealthThreshold
            ? Color.Lerp(fillColor, lowHealthColor, Mathf.PingPong(Time.unscaledTime * 4f, 1f)) // pulse when low
            : fillColor;
        fillImage.color = flashTimer > 0f ? Color.white : c;

        // little shake on hit
        root.anchoredPosition = position + (flashTimer > 0f ? Random.insideUnitCircle * 3f : Vector2.zero);
    }

    private void BuildUI()
    {
        var canvasGO = new GameObject("PlayerHealthBar_Canvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        // Border / frame
        root = NewRect("HealthBar", canvasGO.transform, borderColor, out _);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        root.sizeDelta = size + Vector2.one * border * 2f;
        root.anchoredPosition = position;

        var back = NewRect("Back", root, backColor, out _);
        Stretch(back, border);

        damageRect = NewRect("Damage", back, damageColor, out _);
        Stretch(damageRect, 0f);

        fillRect = NewRect("Fill", back, fillColor, out fillImage);
        Stretch(fillRect, 0f);

        // subtle shine strip along the top of the fill
        var shine = NewRect("Shine", fillRect, new Color(1f, 1f, 1f, 0.18f), out _);
        shine.anchorMin = new Vector2(0f, 0.6f); shine.anchorMax = Vector2.one;
        shine.offsetMin = shine.offsetMax = Vector2.zero;
    }

    private static RectTransform NewRect(string name, Transform parent, Color color, out Image img)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0f, 0.5f);
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }
}
