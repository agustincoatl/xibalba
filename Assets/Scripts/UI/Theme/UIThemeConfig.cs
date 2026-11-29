using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Papel tipográfico de un texto.
/// Auto  = se decide por tamaño (ver UIThemeConfig.TitleMinFontSize).
/// Body  = fuente de lectura (mensajes, HUD).
/// Title = fuente decorativa (títulos, VICTORIA, DERROTA).
/// Label = estilo "grabado" de los botones (Cinzel ExtraBold dorado con contorno grueso y sombra),
///         para textos sobre fondos oscuros: pantallas de Controles y Créditos.
/// (Label va al final para no alterar los valores ya guardados en escenas.)
/// </summary>
public enum ThemeFontRole
{
    Auto,
    Body,
    Title,
    Label
}

/// <summary>A qué textos se aplica el color dorado del tema.</summary>
public enum ThemeTextColorScope
{
    None,              // no cambiar colores
    ButtonLabelsOnly,  // solo las etiquetas de los botones
    AllTexts           // todos los textos que usen una fuente del tema
}

/// <summary>Cómo se escala el sprite de piedra dentro del botón.</summary>
public enum ButtonSpriteScaleMode
{
    FitHeight,        // el sprite ocupa exactamente la altura del botón (los glifos nunca se deforman)
    FixedMultiplier   // se usa Fixed Pixels Per Unit Multiplier para todos los botones
}

/// <summary>Una variante de botón de piedra (gris, marrón, jade, musgo…).</summary>
[Serializable]
public class MayaButtonVariant
{
    [Tooltip("Identificador corto y único: gris, marron, jade, musgo…")]
    public string id = "gris";

    [Tooltip("Sprite del bloque de piedra (Sprite 2D and UI, Point, con bordes 9-slice).")]
    public Sprite sprite;

    [Tooltip("Bordes 9-slice en píxeles (izquierda, abajo, derecha, arriba). " +
             "El Editor los escribe en el .meta del sprite (equivale a mover las líneas verdes del Sprite Editor).")]
    public Vector4 spriteBorder = new Vector4(16f, 10f, 16f, 10f);
}

/// <summary>Regla para elegir variante según el nombre del botón o su texto.</summary>
[Serializable]
public class MayaButtonVariantRule
{
    [Tooltip("Palabras separadas por | (sin acentos, minúsculas). Ej.: exit|salir|regresar")]
    public string keywords = "";

    [Tooltip("Id de la variante a usar si alguna palabra aparece en el nombre del GameObject o en su texto.")]
    public string variantId = "gris";
}

/// <summary>
/// Configuración CENTRAL de la estética de la UI de Xibalbá: tipografía, color de texto,
/// contorno/sombra y botones de piedra (con variantes).
///
/// Vive en Assets/Resources/UIThemeConfig.asset y se carga con Resources.Load,
/// así que ninguna escena guarda referencias a ella: cambiar el aspecto de la UI
/// = editar SOLO este asset (un único archivo en Git, sin tocar ningún .unity).
/// </summary>
[CreateAssetMenu(fileName = "UIThemeConfig", menuName = "Xibalba/UI/UI Theme Config")]
public class UIThemeConfig : ScriptableObject
{
    /// <summary>Nombre del asset dentro de una carpeta Resources (sin extensión).</summary>
    public const string ResourcesPath = "UIThemeConfig";

    /// <summary>Caracteres que se hornean en los atlas: ASCII + español + puntuación tipográfica.</summary>
    public const string DefaultCharacterSet =
        " !\"#$%&'()*+,-./0123456789:;<=>?@" +
        "ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`" +
        "abcdefghijklmnopqrstuvwxyz{|}~" +
        "¡¿ÁÉÍÓÚÜÑáéíóúüñ«»“”‘’–—…·°×";

    // ==================================================================
    // TIPOGRAFÍA GENERAL
    // ==================================================================
    [Header("Tipografía · TextMeshPro (TMP_FontAsset)")]
    [Tooltip("Fuente de lectura: HUD, mensajes, textos largos.")]
    [SerializeField] private TMP_FontAsset bodyFont;

    [Tooltip("Fuente decorativa para títulos. Si está vacía se usa Body Font.")]
    [SerializeField] private TMP_FontAsset titleFont;

    [Header("Tipografía · legacy (.ttf para UnityEngine.UI.Text)")]
    [Tooltip("Archivo .ttf/.otf de lectura. También es la fuente ORIGEN para generar Body Font.")]
    [SerializeField] private Font bodySourceFont;

    [Tooltip("Archivo .ttf/.otf de títulos. También es la fuente ORIGEN para generar Title Font.")]
    [SerializeField] private Font titleSourceFont;

    [Header("Tipografía · reglas")]
    [Tooltip("Aplicar automáticamente el tema a todas las escenas al cargarlas (en memoria, sin modificar los .unity).")]
    [SerializeField] private bool applyOnSceneLoad = true;

    [Tooltip("En modo Auto, los textos con este tamaño o mayor usan la fuente de títulos.")]
    [SerializeField, Min(1f)] private float titleMinFontSize = 48f;

    [Tooltip("Solo reemplazar textos que usan una fuente 'por defecto' de Unity (lista de abajo).")]
    [SerializeField] private bool onlyReplaceDefaultFonts = true;

    [SerializeField] private List<string> replaceableFontNames = new List<string>
    {
        "LiberationSans SDF",
        "LiberationSans SDF - Fallback",
        "LegacyRuntime",
        "Arial"
    };

    // ==================================================================
    // COLOR Y CONTORNO DE TEXTOS GENERALES
    // ==================================================================
    [Header("Texto · color")]
    [Tooltip("Dorado claro que resalta sobre la piedra.")]
    [SerializeField] private Color textColor = new Color32(0xF5, 0xE0, 0x8E, 0xFF);

    [SerializeField] private ThemeTextColorScope textColorScope = ThemeTextColorScope.ButtonLabelsOnly;

    [Header("Texto · contorno (textos generales)")]
    [SerializeField] private bool useOutline = true;
    [SerializeField] private Color outlineColor = new Color32(0x1F, 0x14, 0x0A, 0xFF);
    [SerializeField, Range(0f, 0.5f)] private float tmpOutlineWidth = 0.2f;
    [SerializeField, Range(0f, 0.5f)] private float tmpFaceDilate = 0.1f;
    [SerializeField] private Vector2 legacyOutlineDistance = new Vector2(1.5f, -1.5f);

    [Tooltip("Presets con contorno (los genera el Editor). Si faltan, se crean en runtime.")]
    [SerializeField] private Material bodyOutlineMaterial;
    [SerializeField] private Material titleOutlineMaterial;

    // ==================================================================
    // ETIQUETAS DE BOTÓN (estilo de la referencia: letra gruesa, contorno grueso y sombra)
    // ==================================================================
    [Header("Etiquetas de botón · fuente")]
    [Tooltip("Fuente gruesa para los botones (Cinzel ExtraBold). Vacío = Body Font.")]
    [SerializeField] private TMP_FontAsset buttonLabelFont;

    [Tooltip(".ttf de la fuente de botones (para UI legacy y para generar Button Label Font).")]
    [SerializeField] private Font buttonLabelSourceFont;

    [Header("Etiquetas de botón · contorno y sombra")]
    [SerializeField] private Color labelOutlineColor = new Color32(0x2A, 0x18, 0x0A, 0xFF);
    [SerializeField, Range(0f, 0.5f)] private float labelOutlineWidth = 0.28f;
    [SerializeField, Range(0f, 0.5f)] private float labelFaceDilate = 0.12f;

    [Tooltip("Sombra paralela (Underlay de TMP).")]
    [SerializeField] private Color labelShadowColor = new Color(0.06f, 0.03f, 0.01f, 0.85f);
    [SerializeField] private Vector2 labelShadowOffset = new Vector2(0.6f, -0.6f);
    [SerializeField, Range(0f, 1f)] private float labelShadowDilate = 0.3f;

    [Tooltip("Equivalentes para Text legacy (componentes Outline + Shadow).")]
    [SerializeField] private Vector2 labelLegacyOutlineDistance = new Vector2(2f, -2f);
    [SerializeField] private Vector2 labelLegacyShadowDistance = new Vector2(3f, -3f);

    [Tooltip("Preset de material para las etiquetas (lo genera el Editor). Si falta, se crea en runtime.")]
    [SerializeField] private Material buttonLabelMaterial;

    // ==================================================================
    // BOTONES DE PIEDRA
    // ==================================================================
    [Header("Botones · variantes")]
    [SerializeField] private bool styleButtons = true;

    [SerializeField] private List<MayaButtonVariant> buttonVariants = new List<MayaButtonVariant>();

    [Tooltip("Variante si ninguna regla coincide.")]
    [SerializeField] private string defaultVariantId = "gris";

    [Tooltip("Se evalúan en orden; la primera que coincide gana.")]
    [SerializeField] private List<MayaButtonVariantRule> variantRules = new List<MayaButtonVariantRule>
    {
        new MayaButtonVariantRule { keywords = "play|jugar|start|iniciar|continuar|reintentar|retry", variantId = "gris" },
        new MayaButtonVariantRule { keywords = "control|opcion|option|ajuste", variantId = "marron" },
        new MayaButtonVariantRule { keywords = "credit", variantId = "jade" },
        new MayaButtonVariantRule { keywords = "exit|salir|regresar|volver|back|menu|quit", variantId = "musgo" }
    };

    [Header("Botones · imagen")]
    [SerializeField] private Image.Type buttonImageType = Image.Type.Sliced;
    [SerializeField] private ButtonSpriteScaleMode scaleMode = ButtonSpriteScaleMode.FitHeight;
    [SerializeField, Range(0.1f, 4f)] private float fixedPixelsPerUnitMultiplier = 0.5f;
    [SerializeField] private Color buttonImageColor = Color.white;

    [Header("Botones · transiciones (Color Tint)")]
    [Tooltip("Color Multiplier > 1 permite que Highlighted BRILLE (un tinte normal solo puede oscurecer).")]
    [SerializeField] private ColorBlock buttonColors = DefaultButtonColors();

    [Header("Botones · tamaño y etiquetas")]
    [SerializeField] private bool enforceMinButtonSize = true;
    [SerializeField] private Vector2 minButtonSize = new Vector2(240f, 56f);

    [Tooltip("Margen lateral automático para que la etiqueta no tape los glifos + Auto Size.")]
    [SerializeField] private bool fitLabelsBetweenGlyphs = true;

    [Tooltip("Ensanchar el botón (si sus anclas lo permiten) para que el texto quepa entre los extremos " +
             "sin encogerse, hasta Max Button Width.")]
    [SerializeField] private bool growButtonsToFitLabels = true;

    [SerializeField] private float maxButtonWidth = 520f;

    [Tooltip("Tamaño de letra máximo de la etiqueta respecto al alto interior del botón.")]
    [SerializeField, Range(0.3f, 1f)] private float labelSizeToHeight = 0.72f;

    [Header("Botones · reglas")]
    [Tooltip("Solo restilizar botones con sprite por defecto de Unity (o con una variante del tema).")]
    [SerializeField] private bool onlyReplaceDefaultButtonSprites = true;
    [SerializeField] private List<string> replaceableButtonSpriteNames = new List<string> { "UISprite", "Background" };

    // ==================================================================
    // ESCENAS DE MENÚ (HUD del jugador oculto)
    // ==================================================================
    [Header("Escenas de menú")]
    [Tooltip("Nombres de escena (sin .unity) donde el HUD del jugador (vida, Ch'ulel, ofrendas) NO se muestra. " +
             "Start NO va aquí: es el primer nivel jugable.")]
    [SerializeField] private List<string> menuSceneNames = new List<string> { "Menu", "Controlls", "Credits" };

    // ==================================================================
    // MENSAJES IN-GAME (banner / cartucho maya de MessageManager)
    // ==================================================================
    [Header("Mensajes in-game · prefab y sprites")]
    [Tooltip("Prefab del banner (Assets/Art/Prefabs/UI/BannerMensajeMaya.prefab). Vacío = recuadro negro antiguo.")]
    [SerializeField] private GameObject messageBannerPrefab;

    [Tooltip("Cartucho de piedra tallada con centro oscuro translúcido (9-slice).")]
    [SerializeField] private Sprite bannerSprite;

    [Tooltip("Bordes 9-slice del cartucho en píxeles (izquierda, abajo, derecha, arriba).")]
    [SerializeField] private Vector4 bannerSpriteBorder = new Vector4(16f, 7f, 16f, 7f);

    [Tooltip("0.5 = cada píxel del sprite ocupa 2 unidades de UI (marco grueso y nítido).")]
    [SerializeField, Range(0.1f, 4f)] private float bannerPixelsPerUnitMultiplier = 0.5f;

    [Tooltip("Ornamento de jade a cada lado del texto (vacío = sin ornamentos).")]
    [SerializeField] private Sprite bannerOrnament;

    [SerializeField] private Vector2 bannerOrnamentSize = new Vector2(22f, 22f);

    [Header("Mensajes in-game · texto y posición")]
    [SerializeField, Range(16f, 64f)] private float bannerFontSize = 32f;

    [Tooltip("Mostrar el texto en MAYÚSCULAS (estilo inscripción).")]
    [SerializeField] private bool bannerUppercase = true;

    [Tooltip("Ancho máximo del texto antes de partir en varias líneas (unidades del Canvas 1920×1080).")]
    [SerializeField] private float bannerMaxTextWidth = 900f;

    [Tooltip("Posición del banner anclado abajo al centro (Pivot abajo al centro).")]
    [SerializeField] private Vector2 bannerPosition = new Vector2(0f, 96f);

    [Tooltip("Aire extra entre el marco tallado y el contenido (se suma al ancho del marco).")]
    [SerializeField] private Vector2 bannerExtraPadding = new Vector2(6f, 8f);

    [SerializeField] private float bannerElementSpacing = 14f;

    [Tooltip("Orden de dibujo del Canvas de mensajes (por encima del HUD).")]
    [SerializeField] private int bannerSortingOrder = 400;

    [Header("Mensajes in-game · animación")]
    [SerializeField, Min(0f)] private float bannerFadeIn = 0.25f;
    [SerializeField, Min(0f)] private float bannerFadeOut = 0.3f;

    [Tooltip("Escala inicial al aparecer (1 = sin efecto).")]
    [SerializeField, Range(0.5f, 1f)] private float bannerPopScale = 0.92f;

    [Tooltip("Cuánto sube el banner al aparecer (unidades de UI).")]
    [SerializeField] private float bannerRiseDistance = 18f;

    [Tooltip("Efecto de inscripción: las letras aparecen una a una como talladas.")]
    [SerializeField] private bool bannerInscription = true;

    [SerializeField, Min(1f)] private float bannerCharsPerSecond = 70f;

    // ==================================================================
    // GENERACIÓN DE ATLAS (solo Editor)
    // ==================================================================
    [Header("Generación de atlas TMP (solo Editor)")]
    [SerializeField, Range(24, 128)] private int samplingPointSize = 72;
    [SerializeField, Range(2, 16)] private int atlasPadding = 8;
    [SerializeField] private int atlasSize = 1024;
    [SerializeField, TextArea(3, 6)] private string characterSet = DefaultCharacterSet;

    // ------------------------------------------------------------------
    // Propiedades
    public TMP_FontAsset BodyFont => bodyFont;
    public TMP_FontAsset TitleFont => titleFont;
    public Font BodySourceFont => bodySourceFont;
    public Font TitleSourceFont => titleSourceFont;
    public bool ApplyOnSceneLoad => applyOnSceneLoad;
    public float TitleMinFontSize => titleMinFontSize;

    public Color TextColor => textColor;
    public ThemeTextColorScope TextColorScope => textColorScope;
    public bool UseOutline => useOutline;
    public Color OutlineColor => outlineColor;
    public float TmpOutlineWidth => tmpOutlineWidth;
    public float TmpFaceDilate => tmpFaceDilate;
    public Vector2 LegacyOutlineDistance => legacyOutlineDistance;
    public Material BodyOutlineMaterial => bodyOutlineMaterial;
    public Material TitleOutlineMaterial => titleOutlineMaterial;

    public TMP_FontAsset ButtonLabelFont => buttonLabelFont != null ? buttonLabelFont : bodyFont;
    public Font ButtonLabelSourceFont => buttonLabelSourceFont != null ? buttonLabelSourceFont : bodySourceFont;
    public Color LabelOutlineColor => labelOutlineColor;
    public float LabelOutlineWidth => labelOutlineWidth;
    public float LabelFaceDilate => labelFaceDilate;
    public Color LabelShadowColor => labelShadowColor;
    public Vector2 LabelShadowOffset => labelShadowOffset;
    public float LabelShadowDilate => labelShadowDilate;
    public Vector2 LabelLegacyOutlineDistance => labelLegacyOutlineDistance;
    public Vector2 LabelLegacyShadowDistance => labelLegacyShadowDistance;
    public Material ButtonLabelMaterial => buttonLabelMaterial;

    public bool StyleButtons => styleButtons;
    public IReadOnlyList<MayaButtonVariant> ButtonVariants => buttonVariants;
    public string DefaultVariantId => defaultVariantId;
    public Image.Type ButtonImageType => buttonImageType;
    public ButtonSpriteScaleMode ScaleMode => scaleMode;
    public float FixedPixelsPerUnitMultiplier => fixedPixelsPerUnitMultiplier;
    public Color ButtonImageColor => buttonImageColor;
    public ColorBlock ButtonColors => buttonColors;
    public bool EnforceMinButtonSize => enforceMinButtonSize;
    public Vector2 MinButtonSize => minButtonSize;
    public bool FitLabelsBetweenGlyphs => fitLabelsBetweenGlyphs;
    public bool GrowButtonsToFitLabels => growButtonsToFitLabels;
    public float MaxButtonWidth => maxButtonWidth;
    public float LabelSizeToHeight => labelSizeToHeight;

    public int SamplingPointSize => samplingPointSize;
    public int AtlasPadding => atlasPadding;
    public int AtlasSize => atlasSize;
    public string CharacterSet => string.IsNullOrEmpty(characterSet) ? DefaultCharacterSet : characterSet;
    public IReadOnlyList<string> MenuSceneNames => menuSceneNames;

    public GameObject MessageBannerPrefab => messageBannerPrefab;
    public Sprite BannerSprite => bannerSprite;
    public Vector4 BannerSpriteBorder => bannerSpriteBorder;
    public float BannerPixelsPerUnitMultiplier => bannerPixelsPerUnitMultiplier;
    public Sprite BannerOrnament => bannerOrnament;
    public Vector2 BannerOrnamentSize => bannerOrnamentSize;
    public float BannerFontSize => bannerFontSize;
    public bool BannerUppercase => bannerUppercase;
    public float BannerMaxTextWidth => bannerMaxTextWidth;
    public Vector2 BannerPosition => bannerPosition;
    public Vector2 BannerExtraPadding => bannerExtraPadding;
    public float BannerElementSpacing => bannerElementSpacing;
    public int BannerSortingOrder => bannerSortingOrder;
    public float BannerFadeIn => bannerFadeIn;
    public float BannerFadeOut => bannerFadeOut;
    public float BannerPopScale => bannerPopScale;
    public float BannerRiseDistance => bannerRiseDistance;
    public bool BannerInscription => bannerInscription;
    public float BannerCharsPerSecond => bannerCharsPerSecond;

    // ------------------------------------------------------------------
    // Valores por defecto

    /// <summary>
    /// Normal = piedra tal cual · Highlighted = brillo jade/dorado · Pressed = piedra oscura.
    /// Truco: con Color Multiplier 1.15, Normal se pone a 0.87 (0.87 × 1.15 ≈ 1) y
    /// Highlighted puede superar 1 → la piedra brilla de verdad al pasar el ratón.
    /// </summary>
    public static ColorBlock DefaultButtonColors()
    {
        ColorBlock block = ColorBlock.defaultColorBlock;
        block.normalColor = new Color(0.87f, 0.87f, 0.87f, 1f);
        block.highlightedColor = new Color(0.96f, 1f, 0.84f, 1f);     // brillo jade-dorado
        block.pressedColor = new Color(0.56f, 0.53f, 0.49f, 1f);      // piedra oscura
        block.selectedColor = new Color(0.92f, 0.97f, 0.86f, 1f);     // jade leve (navegación con teclado/mando)
        block.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
        block.colorMultiplier = 1.15f;
        block.fadeDuration = 0.1f;
        return block;
    }

    // ------------------------------------------------------------------
    // Fuentes

    /// <summary>Convierte Auto en Body/Title según el tamaño del texto.</summary>
    public ThemeFontRole ResolveRole(ThemeFontRole role, float fontSize)
    {
        if (role != ThemeFontRole.Auto) return role;
        return fontSize >= titleMinFontSize ? ThemeFontRole.Title : ThemeFontRole.Body;
    }

    /// <summary>Fuente TMP para un papel; cae a la otra si una falta. Puede devolver null.</summary>
    public TMP_FontAsset GetFont(ThemeFontRole role)
    {
        if (role == ThemeFontRole.Label && ButtonLabelFont != null) return ButtonLabelFont;
        if (role == ThemeFontRole.Title && titleFont != null) return titleFont;
        return bodyFont != null ? bodyFont : titleFont;
    }

    /// <summary>Fuente legacy para un papel; cae a la otra si una falta. Puede devolver null.</summary>
    public Font GetLegacyFont(ThemeFontRole role)
    {
        if (role == ThemeFontRole.Label && ButtonLabelSourceFont != null) return ButtonLabelSourceFont;
        if (role == ThemeFontRole.Title && titleSourceFont != null) return titleSourceFont;
        return bodySourceFont != null ? bodySourceFont : titleSourceFont;
    }

    /// <summary>
    /// ¿Este texto usa la fuente "grabada" de las etiquetas? (y es distinta de la de lectura).
    /// Esos textos reciben el estilo completo de etiqueta: dorado, contorno grueso y sombra.
    /// </summary>
    public bool IsLabelFont(UnityEngine.Object font)
    {
        if (font == null) return false;
        if (font == buttonLabelFont && buttonLabelFont != bodyFont) return true;
        return font == buttonLabelSourceFont && buttonLabelSourceFont != bodySourceFont;
    }

    /// <summary>¿Es una de las fuentes (TMP o legacy) del tema?</summary>
    public bool IsThemeFont(UnityEngine.Object font)
    {
        return font != null &&
               (font == bodyFont || font == titleFont || font == buttonLabelFont ||
                font == bodySourceFont || font == titleSourceFont || font == buttonLabelSourceFont);
    }

    public bool CanReplaceFont(UnityEngine.Object currentFont)
    {
        if (!onlyReplaceDefaultFonts || currentFont == null || IsThemeFont(currentFont)) return true;
        return replaceableFontNames != null && replaceableFontNames.Contains(currentFont.name);
    }

    /// <summary>Preset con contorno que corresponde a una fuente (null si no hay).</summary>
    public Material GetOutlineMaterialFor(TMP_FontAsset font)
    {
        if (font == null) return null;
        if (font == bodyFont && bodyOutlineMaterial != null) return bodyOutlineMaterial;
        if (font == titleFont && titleOutlineMaterial != null) return titleOutlineMaterial;
        return null;
    }

    /// <summary>Preset de etiqueta de botón si corresponde a esa fuente (null si no).</summary>
    public Material GetLabelMaterialFor(TMP_FontAsset font)
    {
        if (font == null || buttonLabelMaterial == null) return null;
        return buttonLabelMaterial.mainTexture == font.atlasTexture ? buttonLabelMaterial : null;
    }

    // ------------------------------------------------------------------
    // Variantes de botón

    /// <summary>Busca una variante por id (sin distinguir mayúsculas). Null si no existe.</summary>
    public MayaButtonVariant GetVariant(string id)
    {
        if (string.IsNullOrEmpty(id) || buttonVariants == null) return null;
        foreach (MayaButtonVariant v in buttonVariants)
            if (v != null && string.Equals(v.id, id, StringComparison.OrdinalIgnoreCase)) return v;
        return null;
    }

    /// <summary>
    /// Variante para un botón: override explícito → reglas por nombre/texto → variante por defecto
    /// → primera variante con sprite. Puede devolver null si no hay ninguna configurada.
    /// </summary>
    public MayaButtonVariant ResolveVariant(string overrideId, string objectName, string labelText)
    {
        MayaButtonVariant v = GetVariant(overrideId);
        if (v != null && v.sprite != null) return v;

        string haystack = Normalize(objectName) + " " + Normalize(labelText);
        if (variantRules != null)
        {
            foreach (MayaButtonVariantRule rule in variantRules)
            {
                if (rule == null || string.IsNullOrEmpty(rule.keywords)) continue;
                foreach (string word in rule.keywords.Split('|'))
                {
                    string w = Normalize(word).Trim();
                    if (w.Length == 0 || !haystack.Contains(w)) continue;
                    v = GetVariant(rule.variantId);
                    if (v != null && v.sprite != null) return v;
                }
            }
        }

        v = GetVariant(defaultVariantId);
        if (v != null && v.sprite != null) return v;

        if (buttonVariants != null)
            foreach (MayaButtonVariant any in buttonVariants)
                if (any != null && any.sprite != null) return any;
        return null;
    }

    /// <summary>¿Es el sprite de alguna variante del tema?</summary>
    public bool IsVariantSprite(Sprite sprite)
    {
        if (sprite == null || buttonVariants == null) return false;
        foreach (MayaButtonVariant v in buttonVariants)
            if (v != null && v.sprite == sprite) return true;
        return false;
    }

    public bool CanReplaceButtonSprite(Sprite currentSprite)
    {
        if (!onlyReplaceDefaultButtonSprites || currentSprite == null || IsVariantSprite(currentSprite)) return true;
        return replaceableButtonSpriteNames != null && replaceableButtonSpriteNames.Contains(currentSprite.name);
    }

    /// <summary>Minúsculas y sin acentos ("Créditos" → "creditos").</summary>
    public static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        string decomposed = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }
}
