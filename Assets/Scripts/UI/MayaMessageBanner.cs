using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Banner / cartucho maya para los mensajes in-game ("CHECKPOINT GUARDADO", llaves, puertas, habilidades…).
///
/// Estructura del prefab (Assets/Art/Prefabs/UI/BannerMensajeMaya.prefab):
///   BannerMensajeMaya  [Image 9-slice · CanvasGroup · HorizontalLayoutGroup · ContentSizeFitter · este script]
///     ├─ OrnamentoIzq  [Image · LayoutElement]
///     ├─ Texto         [TextMeshProUGUI · LayoutElement]
///     └─ OrnamentoDer  [Image · LayoutElement]
///
/// - El cartucho se ajusta al ancho del texto (hasta un máximo y luego parte en líneas).
/// - El relleno interno se calcula desde los bordes 9-slice: el texto nunca toca el marco tallado.
/// - El estilo (sprite, fuente, color, tiempos) se lee de Resources/UIThemeConfig al iniciar,
///   así que se cambia en un solo asset sin tocar el prefab ni las escenas.
/// - Usa tiempo NO escalado: funciona aunque el juego esté en pausa (Time.timeScale = 0).
///
/// Normalmente lo crea MessageManager; no hace falta ponerlo en ninguna escena.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
[AddComponentMenu("Xibalba/UI/Maya Message Banner")]
public class MayaMessageBanner : MonoBehaviour
{
    [Header("Referencias (se buscan solas si están vacías)")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image background;
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private LayoutElement textLayout;
    [SerializeField] private HorizontalLayoutGroup layoutGroup;
    [SerializeField] private Image leftOrnament;
    [SerializeField] private Image rightOrnament;

    [Header("Estilo")]
    [Tooltip("Aplicar sprite, fuente, color, márgenes y tiempos del UIThemeConfig al iniciar.")]
    [SerializeField] private bool applyThemeOnAwake = true;

    [Header("Animación (se sobrescribe con el UIThemeConfig si Apply Theme On Awake está activo)")]
    [SerializeField, Min(0f)] private float fadeInTime = 0.25f;
    [SerializeField, Min(0f)] private float fadeOutTime = 0.3f;
    [SerializeField, Range(0.5f, 1f)] private float popScale = 0.92f;
    [SerializeField] private float riseDistance = 18f;
    [SerializeField] private bool inscriptionEffect = true;
    [SerializeField, Min(1f)] private float charactersPerSecond = 70f;

    [Header("Tamaño del texto")]
    [SerializeField] private float maxTextWidth = 900f;
    [SerializeField] private float minTextWidth = 120f;

    private RectTransform rect;
    private Vector2 restPosition;
    private bool restPositionStored;
    private Coroutine running;

    /// <summary>True mientras hay un mensaje en pantalla (incluye las animaciones).</summary>
    public bool IsShowing { get; private set; }

    // ==================================================================
    // Creación desde el tema
    // ==================================================================

    /// <summary>
    /// Crea un Canvas overlay propio y el banner a partir del prefab del UIThemeConfig.
    /// Devuelve null si no hay config o prefab (MessageManager usa entonces el recuadro antiguo).
    /// </summary>
    public static MayaMessageBanner CreateFromTheme(Transform parent)
    {
        UIThemeConfig cfg = GameTheme.Config;
        if (cfg == null || cfg.MessageBannerPrefab == null) return null;

        var canvasGO = new GameObject("MessageCanvasMaya", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        if (parent != null) canvasGO.transform.SetParent(parent, false);

        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = cfg.BannerSortingOrder;

        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject instance = Instantiate(cfg.MessageBannerPrefab, canvasGO.transform, false);
        instance.name = "BannerMensajeMaya";

        MayaMessageBanner banner = instance.GetComponent<MayaMessageBanner>();
        if (banner == null)
        {
            Debug.LogWarning("[MayaMessageBanner] El prefab del UIThemeConfig no tiene el componente MayaMessageBanner.");
            Destroy(canvasGO);
            return null;
        }

        // Posición abajo al centro según el config
        var r = (RectTransform)instance.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
        r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = cfg.BannerPosition;
        banner.restPosition = cfg.BannerPosition;
        banner.restPositionStored = true;
        return banner;
    }

    // ==================================================================
    // Ciclo de vida
    // ==================================================================

    private void Awake()
    {
        rect = (RectTransform)transform;
        FindMissingReferences();
        if (applyThemeOnAwake) ApplyTheme(GameTheme.Config);
        if (!restPositionStored) { restPosition = rect.anchoredPosition; restPositionStored = true; }
        HideImmediate();
    }

    // ==================================================================
    // API
    // ==================================================================

    /// <summary>
    /// Muestra un mensaje: aparece, se mantiene <paramref name="holdSeconds"/> segundos y desaparece.
    /// Pensado para usarse con yield return (MessageManager encadena así su cola).
    /// </summary>
    public IEnumerator Play(string message, float holdSeconds)
    {
        if (string.IsNullOrWhiteSpace(message)) yield break;
        if (canvasGroup == null || messageText == null)
        {
            Debug.LogWarning("[MayaMessageBanner] Faltan referencias (CanvasGroup o Texto).", this);
            yield break;
        }

        IsShowing = true;
        gameObject.SetActive(true);
        SetMessage(message);

        // --- Aparición: fundido + escala + subida, y la inscripción letra a letra en paralelo
        int totalCharacters = messageText.textInfo != null ? messageText.textInfo.characterCount : message.Length;
        messageText.maxVisibleCharacters = inscriptionEffect ? 0 : int.MaxValue;
        float inscriptionTime = inscriptionEffect ? totalCharacters / Mathf.Max(1f, charactersPerSecond) : 0f;

        float t = 0f;
        float total = Mathf.Max(fadeInTime, inscriptionTime);
        while (t < total)
        {
            t += Time.unscaledDeltaTime;
            float k = fadeInTime > 0f ? Mathf.Clamp01(t / fadeInTime) : 1f;
            float eased = 1f - (1f - k) * (1f - k);                       // ease-out
            canvasGroup.alpha = eased;
            rect.localScale = Vector3.one * Mathf.Lerp(popScale, 1f, eased);
            rect.anchoredPosition = restPosition + Vector2.down * (riseDistance * (1f - eased));

            if (inscriptionEffect)
                messageText.maxVisibleCharacters = Mathf.Min(totalCharacters, Mathf.CeilToInt(t * charactersPerSecond));
            yield return null;
        }

        canvasGroup.alpha = 1f;
        rect.localScale = Vector3.one;
        rect.anchoredPosition = restPosition;
        messageText.maxVisibleCharacters = int.MaxValue;

        // --- Permanencia
        if (holdSeconds > 0f)
        {
            float wait = 0f;
            while (wait < holdSeconds) { wait += Time.unscaledDeltaTime; yield return null; }
        }

        // --- Desaparición
        t = 0f;
        while (t < fadeOutTime)
        {
            t += Time.unscaledDeltaTime;
            canvasGroup.alpha = 1f - Mathf.Clamp01(t / fadeOutTime);
            yield return null;
        }

        HideImmediate();
    }

    /// <summary>Muestra un mensaje sin depender de MessageManager (útil para pruebas o tutoriales propios).</summary>
    public void Show(string message, float holdSeconds = 2f)
    {
        if (running != null) StopCoroutine(running);
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        running = StartCoroutine(PlayAndRelease(message, holdSeconds));
    }

    /// <summary>Oculta el banner al instante (MessageManager.Clear lo usa al reintentar).</summary>
    public void HideImmediate()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        IsShowing = false;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
        if (rect != null)
        {
            rect.localScale = Vector3.one;
            if (restPositionStored) rect.anchoredPosition = restPosition;
        }
        gameObject.SetActive(false);
    }

    /// <summary>Pone el texto y ajusta el ancho del cartucho (hasta Max Text Width; luego varias líneas).</summary>
    public void SetMessage(string message)
    {
        if (messageText == null) return;
        messageText.text = message ?? string.Empty;

        if (textLayout != null)
        {
            Vector2 preferred = messageText.GetPreferredValues(messageText.text, maxTextWidth, 0f);
            textLayout.preferredWidth = Mathf.Clamp(preferred.x, minTextWidth, maxTextWidth);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(rect != null ? rect : (RectTransform)transform);
        messageText.ForceMeshUpdate(true, true);
    }

    /// <summary>
    /// Aplica el estilo del tema: cartucho 9-slice, ornamentos, fuente maya dorada con contorno y sombra,
    /// relleno interno según los bordes tallados y tiempos de animación.
    /// </summary>
    public void ApplyTheme(UIThemeConfig cfg)
    {
        if (cfg == null) return;

        if (background != null && cfg.BannerSprite != null)
        {
            background.sprite = cfg.BannerSprite;
            background.type = Image.Type.Sliced;
            background.fillCenter = true;
            background.pixelsPerUnitMultiplier = cfg.BannerPixelsPerUnitMultiplier;
            background.color = Color.white;
            background.raycastTarget = false;
        }

        foreach (Image ornament in new[] { leftOrnament, rightOrnament })
        {
            if (ornament == null) continue;
            bool show = cfg.BannerOrnament != null;
            ornament.gameObject.SetActive(show);
            if (!show) continue;
            ornament.sprite = cfg.BannerOrnament;
            ornament.preserveAspect = true;
            ornament.raycastTarget = false;
            var le = ornament.GetComponent<LayoutElement>();
            if (le != null) { le.preferredWidth = le.minWidth = cfg.BannerOrnamentSize.x; le.preferredHeight = le.minHeight = cfg.BannerOrnamentSize.y; }
        }

        if (messageText != null)
        {
            TMP_FontAsset font = cfg.ButtonLabelFont;
            if (font != null) messageText.font = font;
            Material material = GameTheme.GetLabelMaterial(messageText.font, cfg);   // contorno grueso + sombra
            if (material != null) messageText.fontSharedMaterial = material;
            messageText.color = cfg.TextColor;
            messageText.fontSize = cfg.BannerFontSize;
            messageText.enableAutoSizing = false;
            messageText.fontStyle = cfg.BannerUppercase ? FontStyles.UpperCase : FontStyles.Normal;
            messageText.alignment = TextAlignmentOptions.Center;
            messageText.textWrappingMode = TextWrappingModes.Normal;
            messageText.richText = false;
            messageText.raycastTarget = false;
            messageText.margin = Vector4.zero;
        }

        if (layoutGroup != null)
        {
            // Relleno = ancho del marco tallado (borde 9-slice / multiplicador) + aire extra
            float scale = 1f / Mathf.Max(0.01f, cfg.BannerPixelsPerUnitMultiplier);
            Vector4 b = cfg.BannerSpriteBorder;   // (izq, abajo, der, arriba)
            layoutGroup.padding = new RectOffset(
                Mathf.RoundToInt(b.x * scale + cfg.BannerExtraPadding.x),
                Mathf.RoundToInt(b.z * scale + cfg.BannerExtraPadding.x),
                Mathf.RoundToInt(b.w * scale + cfg.BannerExtraPadding.y),
                Mathf.RoundToInt(b.y * scale + cfg.BannerExtraPadding.y));
            layoutGroup.spacing = cfg.BannerElementSpacing;
        }

        maxTextWidth = cfg.BannerMaxTextWidth;
        fadeInTime = cfg.BannerFadeIn;
        fadeOutTime = cfg.BannerFadeOut;
        popScale = cfg.BannerPopScale;
        riseDistance = cfg.BannerRiseDistance;
        inscriptionEffect = cfg.BannerInscription;
        charactersPerSecond = cfg.BannerCharsPerSecond;
    }

    // ==================================================================
    // Internos
    // ==================================================================

    private IEnumerator PlayAndRelease(string message, float holdSeconds)
    {
        yield return Play(message, holdSeconds);
        running = null;
    }

    private void FindMissingReferences()
    {
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        if (background == null) background = GetComponent<Image>();
        if (layoutGroup == null) layoutGroup = GetComponent<HorizontalLayoutGroup>();
        if (messageText == null) messageText = GetComponentInChildren<TMP_Text>(true);
        if (textLayout == null && messageText != null) textLayout = messageText.GetComponent<LayoutElement>();

        if (leftOrnament == null || rightOrnament == null)
        {
            foreach (Image image in GetComponentsInChildren<Image>(true))
            {
                if (image == background) continue;
                if (leftOrnament == null && image.name.Contains("Izq")) leftOrnament = image;
                else if (rightOrnament == null && image.name.Contains("Der")) rightOrnament = image;
            }
        }
    }

#if UNITY_EDITOR
    [ContextMenu("Probar mensaje (solo en Play)")]
    private void TestMessage()
    {
        if (Application.isPlaying) Show("Checkpoint guardado", 2f);
        else Debug.Log("[MayaMessageBanner] Entra en Play para probar la animación.");
    }
#endif
}
