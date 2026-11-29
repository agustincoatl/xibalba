using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Punto de acceso estático al tema de UI (UIThemeConfig en Resources).
///
/// - Se auto-inicializa al arrancar el juego: no hay que añadirlo a ninguna escena.
/// - En cada carga de escena aplica fuentes, colores, contornos y botones de piedra
///   EN MEMORIA: los archivos .unity no se modifican → sin conflictos en Git.
/// - Cada botón recibe una variante de piedra (gris, marrón, jade, musgo) según las
///   reglas del config (nombre del objeto o texto) o un MayaUIApplier con variante fija.
/// - La UI creada por código (GameManager, GameOverManager, MessageManager) usa
///   GameTheme.LegacyFont(...), GameTheme.StyleButton(...) y GameTheme.ApplyTextStyle(...).
/// </summary>
public static class GameTheme
{
    private static UIThemeConfig config;
    private static bool loadAttempted;
    private static bool missingVariantWarned;
    private static Font builtinLegacyFont;

    // IDs de propiedades del shader TMP SDF
    private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int FaceDilateId = Shader.PropertyToID("_FaceDilate");
    private static readonly int UnderlayColorId = Shader.PropertyToID("_UnderlayColor");
    private static readonly int UnderlayOffsetXId = Shader.PropertyToID("_UnderlayOffsetX");
    private static readonly int UnderlayOffsetYId = Shader.PropertyToID("_UnderlayOffsetY");
    private static readonly int UnderlayDilateId = Shader.PropertyToID("_UnderlayDilate");
    private static readonly int UnderlaySoftnessId = Shader.PropertyToID("_UnderlaySoftness");

    /// <summary>Materiales creados en runtime (uno por fuente, compartidos por todos los textos).</summary>
    private static readonly Dictionary<TMP_FontAsset, Material> runtimeOutlineMaterials = new Dictionary<TMP_FontAsset, Material>();
    private static readonly Dictionary<TMP_FontAsset, Material> runtimeLabelMaterials = new Dictionary<TMP_FontAsset, Material>();

    /// <summary>Config cargada desde Resources. Puede ser null si el asset no existe.</summary>
    public static UIThemeConfig Config
    {
        get
        {
            if (config == null && !loadAttempted)
            {
                loadAttempted = true;
                config = Resources.Load<UIThemeConfig>(UIThemeConfig.ResourcesPath);
                if (config == null)
                    Debug.LogWarning("[GameTheme] No se encontró Resources/" + UIThemeConfig.ResourcesPath +
                                     ".asset. Se mantiene la UI por defecto. Créalo en Xibalba > UI Maya.");
            }
            return config;
        }
    }

    // ==================================================================
    // Inicialización automática
    // ==================================================================

    /// <summary>Limpia estáticos (necesario con "Enter Play Mode Options" sin recarga de dominio).</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        config = null;
        loadAttempted = false;
        missingVariantWarned = false;
        runtimeOutlineMaterials.Clear();
        runtimeLabelMaterials.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        // La primera escena ya se cargó antes de este punto: la procesamos aquí.
        for (int i = 0; i < SceneManager.sceneCount; i++)
            OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        UIThemeConfig cfg = Config;
        if (cfg == null || !cfg.ApplyOnSceneLoad || !scene.IsValid() || !scene.isLoaded) return;

        foreach (GameObject root in scene.GetRootGameObjects())
            ApplyToHierarchy(root, skipOwnedByApplier: true);
    }

    // ==================================================================
    // API para UI legacy creada por código
    // ==================================================================

    /// <summary>Fuente legacy según el tamaño (≥ TitleMinFontSize → títulos). Nunca devuelve null.</summary>
    public static Font LegacyFont(int fontSize)
    {
        UIThemeConfig cfg = Config;
        return LegacyFont(cfg != null ? cfg.ResolveRole(ThemeFontRole.Auto, fontSize) : ThemeFontRole.Body);
    }

    /// <summary>Fuente legacy para un papel concreto. Nunca devuelve null.</summary>
    public static Font LegacyFont(ThemeFontRole role)
    {
        UIThemeConfig cfg = Config;
        Font font = cfg != null ? cfg.GetLegacyFont(role == ThemeFontRole.Auto ? ThemeFontRole.Body : role) : null;
        return font != null ? font : BuiltinLegacyFont();
    }

    /// <summary>Fuente TMP para un papel concreto. Puede ser null si no hay config.</summary>
    public static TMP_FontAsset TmpFont(ThemeFontRole role)
    {
        UIThemeConfig cfg = Config;
        return cfg != null ? cfg.GetFont(role == ThemeFontRole.Auto ? ThemeFontRole.Body : role) : null;
    }

    private static Font BuiltinLegacyFont()
    {
        if (builtinLegacyFont == null)
            builtinLegacyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return builtinLegacyFont;
    }

    // ==================================================================
    // Jerarquías completas
    // ==================================================================

    /// <summary>
    /// Aplica el tema (fuentes, color, contorno y botones de piedra) bajo <paramref name="root"/>.
    /// </summary>
    /// <param name="role">Papel tipográfico de los textos generales. Auto = por tamaño.</param>
    /// <param name="force">Ignorar las reglas "solo fuentes/sprites por defecto".</param>
    /// <param name="skipOwnedByApplier">Saltar lo que gobierna un MayaUIApplier (lo usa la pasada automática).</param>
    /// <param name="onChanged">Se llama ANTES de modificar cada objeto (el Editor lo usa para Undo).</param>
    /// <param name="overrideConfig">Config a usar en lugar de la de Resources.</param>
    /// <param name="styleTexts">Aplicar fuente/color/contorno a los textos.</param>
    /// <param name="styleButtons">Aplicar la piedra, transiciones y estilo de etiqueta a los botones.</param>
    /// <param name="variantOverride">Id de variante forzada para todos los botones (null = reglas).</param>
    /// <returns>Número de textos y botones modificados.</returns>
    public static int ApplyToHierarchy(GameObject root, ThemeFontRole role = ThemeFontRole.Auto, bool force = false,
        bool skipOwnedByApplier = false, Action<Object> onChanged = null, UIThemeConfig overrideConfig = null,
        bool styleTexts = true, bool styleButtons = true, string variantOverride = null)
    {
        if (root == null) return 0;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null) return 0;

        int changed = 0;

        if (styleTexts)
        {
            foreach (TMP_Text tmp in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (skipOwnedByApplier && IsOwnedByApplier(tmp)) continue;
                bool isLabel = tmp.GetComponentInParent<Button>(true) != null;
                bool a = ApplyTo(tmp, role, force, onChanged, cfg);
                bool b = ApplyTextStyle(tmp, isLabel, onChanged, cfg);
                if (a || b) changed++;
            }

            foreach (Text legacy in root.GetComponentsInChildren<Text>(true))
            {
                if (skipOwnedByApplier && IsOwnedByApplier(legacy)) continue;
                bool isLabel = legacy.GetComponentInParent<Button>(true) != null;
                bool a = ApplyTo(legacy, role, force, onChanged, cfg);
                bool b = ApplyTextStyle(legacy, isLabel, onChanged, cfg);
                if (a || b) changed++;
            }
        }

        if (styleButtons)
        {
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
            {
                if (skipOwnedByApplier && IsOwnedByApplier(button)) continue;
                if (StyleButton(button, force, onChanged, cfg, styleTexts, variantOverride)) changed++;
            }
        }

        return changed;
    }

    private static bool IsOwnedByApplier(Component component)
    {
        return component != null && component.GetComponentInParent<MayaUIApplier>(true) != null;
    }

    // ==================================================================
    // Fuentes de textos generales
    // ==================================================================

    /// <summary>Aplica la fuente del tema a un texto TextMeshPro. Devuelve true si cambió.</summary>
    public static bool ApplyTo(TMP_Text text, ThemeFontRole role = ThemeFontRole.Auto, bool force = false,
        Action<Object> onChanged = null, UIThemeConfig overrideConfig = null)
    {
        if (text == null) return false;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null) return false;
        if (!force && !cfg.CanReplaceFont(text.font)) return false;

        TMP_FontAsset target = cfg.GetFont(cfg.ResolveRole(role, text.fontSize));
        if (target == null || text.font == target) return false;

        onChanged?.Invoke(text);
        text.font = target;
        return true;
    }

    /// <summary>Aplica la fuente del tema a un texto legacy (UnityEngine.UI.Text). Devuelve true si cambió.</summary>
    public static bool ApplyTo(Text text, ThemeFontRole role = ThemeFontRole.Auto, bool force = false,
        Action<Object> onChanged = null, UIThemeConfig overrideConfig = null)
    {
        if (text == null) return false;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null) return false;
        if (!force && !cfg.CanReplaceFont(text.font)) return false;

        Font target = cfg.GetLegacyFont(cfg.ResolveRole(role, text.fontSize));
        if (target == null || text.font == target) return false;

        onChanged?.Invoke(text);
        text.font = target;
        return true;
    }

    // ==================================================================
    // Color y contorno de textos generales
    // ==================================================================

    /// <summary>
    /// Dorado + contorno en un texto TMP que use una fuente del tema. Devuelve true si cambió algo.
    /// </summary>
    public static bool ApplyTextStyle(TMP_Text text, bool isButtonLabel, Action<Object> onChanged = null,
        UIThemeConfig overrideConfig = null)
    {
        if (text == null) return false;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null || !cfg.IsThemeFont(text.font)) return false;

        bool changed = false;
        bool engraved = cfg.IsLabelFont(text.font);          // rol Label: estilo completo de etiqueta
        if ((engraved ? cfg.TextColorScope != ThemeTextColorScope.None : ShouldColor(cfg, isButtonLabel)) &&
            text.color != cfg.TextColor)
        {
            onChanged?.Invoke(text);
            text.color = cfg.TextColor;
            changed = true;
        }

        if (engraved)
        {
            Material label = GetLabelMaterial(text.font, cfg);   // contorno grueso + sombra
            if (label != null && text.fontSharedMaterial != label)
            {
                onChanged?.Invoke(text);
                text.fontSharedMaterial = label;
                text.UpdateMeshPadding();
                changed = true;
            }
        }
        else if (cfg.UseOutline)
        {
            Material outline = GetOutlineMaterial(text.font, cfg);
            if (outline != null && text.fontSharedMaterial != outline)
            {
                onChanged?.Invoke(text);
                text.fontSharedMaterial = outline;
                text.UpdateMeshPadding();
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Dorado + componente Outline en un texto legacy del tema. Devuelve true si cambió algo.</summary>
    public static bool ApplyTextStyle(Text text, bool isButtonLabel, Action<Object> onChanged = null,
        UIThemeConfig overrideConfig = null)
    {
        if (text == null) return false;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null || !cfg.IsThemeFont(text.font)) return false;

        bool changed = false;
        bool engraved = cfg.IsLabelFont(text.font);
        if ((engraved ? cfg.TextColorScope != ThemeTextColorScope.None : ShouldColor(cfg, isButtonLabel)) &&
            text.color != cfg.TextColor)
        {
            onChanged?.Invoke(text);
            text.color = cfg.TextColor;
            changed = true;
        }

        if (engraved)
        {
            changed |= SetLegacyEffect<Outline>(text, cfg.LabelOutlineColor, cfg.LabelLegacyOutlineDistance, onChanged);
            changed |= SetLegacyEffect<Shadow>(text, cfg.LabelShadowColor, cfg.LabelLegacyShadowDistance, onChanged);
        }
        else if (cfg.UseOutline)
        {
            changed |= SetLegacyEffect<Outline>(text, cfg.OutlineColor, cfg.LegacyOutlineDistance, onChanged);
        }
        return changed;
    }

    private static bool ShouldColor(UIThemeConfig cfg, bool isButtonLabel)
    {
        switch (cfg.TextColorScope)
        {
            case ThemeTextColorScope.AllTexts: return true;
            case ThemeTextColorScope.ButtonLabelsOnly: return isButtonLabel;
            default: return false;
        }
    }

    /// <summary>
    /// Añade o ajusta un efecto legacy EXACTO (Outline o Shadow; Outline hereda de Shadow,
    /// por eso se compara el tipo exacto). Devuelve true si lo añadió.
    /// </summary>
    private static bool SetLegacyEffect<T>(Text text, Color color, Vector2 distance, Action<Object> onChanged) where T : Shadow
    {
        T effect = null;
        foreach (Shadow s in text.GetComponents<Shadow>())
            if (s != null && s.GetType() == typeof(T)) { effect = (T)s; break; }

        bool added = false;
        if (effect == null)
        {
#if UNITY_EDITOR
            // En Modo Edición se registra con Undo para que se guarde en la escena/prefab.
            effect = Application.isPlaying ? text.gameObject.AddComponent<T>() : UnityEditor.Undo.AddComponent<T>(text.gameObject);
#else
            effect = text.gameObject.AddComponent<T>();
#endif
            added = true;
        }
        else
        {
            onChanged?.Invoke(effect);
        }

        if (effect != null)
        {
            effect.effectColor = color;
            effect.effectDistance = distance;
            effect.useGraphicAlpha = true;
        }
        return added;
    }

    // ==================================================================
    // Materiales TMP (contorno general y estilo de etiqueta)
    // ==================================================================

    /// <summary>
    /// Material con contorno para textos generales: preset del config o, en Play Mode, uno en memoria.
    /// Fuera de Play Mode solo usa presets (no se guardan materiales temporales en escenas/prefabs).
    /// </summary>
    public static Material GetOutlineMaterial(TMP_FontAsset font, UIThemeConfig cfg)
    {
        if (font == null || cfg == null || font.material == null) return null;
        Material preset = cfg.GetOutlineMaterialFor(font);
        if (preset != null) return preset;
        return GetRuntimeMaterial(runtimeOutlineMaterials, font, " (Contorno runtime)", m => ConfigureOutlineMaterial(m, cfg));
    }

    /// <summary>Material de etiqueta de botón (contorno grueso + sombra) para una fuente.</summary>
    public static Material GetLabelMaterial(TMP_FontAsset font, UIThemeConfig cfg)
    {
        if (font == null || cfg == null || font.material == null) return null;
        Material preset = cfg.GetLabelMaterialFor(font);
        if (preset != null) return preset;
        return GetRuntimeMaterial(runtimeLabelMaterials, font, " (Botón runtime)", m => ConfigureLabelMaterial(m, cfg));
    }

    private static Material GetRuntimeMaterial(Dictionary<TMP_FontAsset, Material> cache, TMP_FontAsset font,
        string suffix, Action<Material> configure)
    {
        if (!Application.isPlaying) return null;
        if (cache.TryGetValue(font, out Material cached) && cached != null) return cached;

        var material = new Material(font.material) { name = font.name + suffix };
        configure(material);
        cache[font] = material;
        return material;
    }

    /// <summary>Activa y ajusta el contorno de textos generales en un material TMP (lo usa también el Editor).</summary>
    public static void ConfigureOutlineMaterial(Material material, UIThemeConfig cfg)
    {
        if (material == null || cfg == null) return;
        material.EnableKeyword(ShaderUtilities.Keyword_Outline);
        SetFloat(material, OutlineWidthId, cfg.TmpOutlineWidth);
        SetColor(material, OutlineColorId, cfg.OutlineColor);
        SetFloat(material, FaceDilateId, cfg.TmpFaceDilate);
    }

    /// <summary>Contorno grueso + sombra (Underlay) para etiquetas de botón (lo usa también el Editor).</summary>
    public static void ConfigureLabelMaterial(Material material, UIThemeConfig cfg)
    {
        if (material == null || cfg == null) return;
        material.EnableKeyword(ShaderUtilities.Keyword_Outline);
        material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        SetFloat(material, OutlineWidthId, cfg.LabelOutlineWidth);
        SetColor(material, OutlineColorId, cfg.LabelOutlineColor);
        SetFloat(material, FaceDilateId, cfg.LabelFaceDilate);
        SetColor(material, UnderlayColorId, cfg.LabelShadowColor);
        SetFloat(material, UnderlayOffsetXId, cfg.LabelShadowOffset.x);
        SetFloat(material, UnderlayOffsetYId, cfg.LabelShadowOffset.y);
        SetFloat(material, UnderlayDilateId, cfg.LabelShadowDilate);
        SetFloat(material, UnderlaySoftnessId, 0f);   // sombra dura, estilo pixel art
    }

    private static void SetFloat(Material m, int id, float v) { if (m.HasProperty(id)) m.SetFloat(id, v); }
    private static void SetColor(Material m, int id, Color c) { if (m.HasProperty(id)) m.SetColor(id, c); }

    // ==================================================================
    // Botones de piedra
    // ==================================================================

    /// <summary>
    /// Aplica a un botón: variante de piedra (Image Sliced), escala, transiciones Color Tint,
    /// tamaño mínimo y estilo de etiqueta. Devuelve true si cambió algo.
    /// </summary>
    /// <param name="variantOverride">Id de variante forzada (gris, marron, jade, musgo). Null/vacío = reglas del config.</param>
    public static bool StyleButton(Button button, bool force = false, Action<Object> onChanged = null,
        UIThemeConfig overrideConfig = null, bool styleLabels = true, string variantOverride = null)
    {
        if (button == null) return false;
        UIThemeConfig cfg = overrideConfig != null ? overrideConfig : Config;
        if (cfg == null || !cfg.StyleButtons) return false;

        Image image = button.targetGraphic as Image;
        if (image == null) image = button.GetComponent<Image>();
        if (image == null) return false;                       // botón sin Image: no se toca
        if (!force && !cfg.CanReplaceButtonSprite(image.sprite)) return false;

        MayaButtonVariant variant = cfg.ResolveVariant(variantOverride, button.name, GetLabelText(button));
        if (variant == null || variant.sprite == null)
        {
            if (!missingVariantWarned)
            {
                missingVariantWarned = true;
                Debug.LogWarning("[GameTheme] UIThemeConfig no tiene variantes de botón con sprite: los botones no se restilizan.");
            }
            return false;
        }

        // --- Tamaño mínimo (antes de calcular la escala)
        var rect = button.transform as RectTransform;
        if (rect != null && rect.parent is RectTransform layoutParent &&
            (IsLayoutControlled(rect, 0) || IsLayoutControlled(rect, 1)))
            LayoutRebuilder.ForceRebuildLayoutImmediate(layoutParent);   // medir con el tamaño que da el LayoutGroup
        if (cfg.EnforceMinButtonSize && rect != null) EnsureMinSize(rect, cfg.MinButtonSize, onChanged);

        // --- Piedra en 9-slice
        onChanged?.Invoke(image);
        image.sprite = variant.sprite;
        image.type = cfg.ButtonImageType;
        image.fillCenter = true;
        image.color = cfg.ButtonImageColor;
        image.pixelsPerUnitMultiplier = ComputePixelsPerUnitMultiplier(image, rect, cfg);

        // --- Transiciones (no se tocan botones con Animator propio)
        if (button.transition != Selectable.Transition.Animation)
        {
            onChanged?.Invoke(button);
            button.transition = Selectable.Transition.ColorTint;
            button.colors = cfg.ButtonColors;
            if (button.targetGraphic == null) button.targetGraphic = image;
        }

        // --- Etiquetas: fuente gruesa + dorado + contorno + sombra
        if (styleLabels)
        {
            foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
                ApplyButtonLabel(label, cfg, onChanged);
            foreach (Text label in button.GetComponentsInChildren<Text>(true))
                ApplyButtonLabel(label, cfg, onChanged);
        }

        if (cfg.FitLabelsBetweenGlyphs && rect != null)
        {
            foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
                FitLabelBetweenGlyphs(label, rect, image, cfg, onChanged);
            foreach (Text label in button.GetComponentsInChildren<Text>(true))
                FitLegacyLabelBetweenGlyphs(label, rect, image, onChanged);
        }

        return true;
    }

    /// <summary>Estilo de la referencia en una etiqueta TMP: Cinzel ExtraBold, #F5E08E, contorno grueso y sombra.</summary>
    public static bool ApplyButtonLabel(TMP_Text label, UIThemeConfig cfg, Action<Object> onChanged = null)
    {
        if (label == null || cfg == null || !cfg.CanReplaceFont(label.font)) return false;

        TMP_FontAsset font = cfg.ButtonLabelFont;
        if (font == null) return false;

        onChanged?.Invoke(label);
        if (label.font != font) label.font = font;
        if (cfg.TextColorScope != ThemeTextColorScope.None) label.color = cfg.TextColor;

        Material material = GetLabelMaterial(font, cfg);
        if (material != null && label.fontSharedMaterial != material)
        {
            label.fontSharedMaterial = material;
            label.UpdateMeshPadding();
        }
        return true;
    }

    /// <summary>Equivalente legacy: fuente gruesa + dorado + Outline + Shadow.</summary>
    public static bool ApplyButtonLabel(Text label, UIThemeConfig cfg, Action<Object> onChanged = null)
    {
        if (label == null || cfg == null || !cfg.CanReplaceFont(label.font)) return false;

        Font font = cfg.ButtonLabelSourceFont;
        if (font == null) return false;

        onChanged?.Invoke(label);
        label.font = font;
        if (cfg.TextColorScope != ThemeTextColorScope.None) label.color = cfg.TextColor;
        SetLegacyEffect<Outline>(label, cfg.LabelOutlineColor, cfg.LabelLegacyOutlineDistance, onChanged);
        SetLegacyEffect<Shadow>(label, cfg.LabelShadowColor, cfg.LabelLegacyShadowDistance, onChanged);
        return true;
    }

    private static string GetLabelText(Button button)
    {
        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) return tmp.text;
        Text legacy = button.GetComponentInChildren<Text>(true);
        return legacy != null ? legacy.text : string.Empty;
    }

    /// <summary>
    /// FitHeight: el sprite ocupa exactamente la altura del botón, así los glifos y las
    /// enredaderas nunca se deforman (solo se estira la franja lisa del centro).
    /// </summary>
    public static float ComputePixelsPerUnitMultiplier(Image image, RectTransform rect, UIThemeConfig cfg)
    {
        if (cfg == null) return 1f;
        float height = EffectiveSize(rect).y;
        if (cfg.ScaleMode == ButtonSpriteScaleMode.FixedMultiplier || image == null || image.sprite == null ||
            height <= 0.01f)
            return cfg.FixedPixelsPerUnitMultiplier;

        float refPpu = image.canvas != null ? image.canvas.referencePixelsPerUnit : 100f;
        float spritePpu = Mathf.Max(0.01f, image.sprite.pixelsPerUnit);
        float multiplier = image.sprite.rect.height * refPpu / (spritePpu * height);
        return Mathf.Clamp(multiplier, 0.05f, 10f);
    }

    /// <summary>
    /// Tamaño real del RectTransform. Si todavía es 0 (los tamaños que controla un LayoutGroup no se
    /// guardan en la escena y valen 0 hasta que el layout se reconstruye), usa el tamaño preferido
    /// del LayoutElement para no calcular escalas ni letras con un botón "vacío".
    /// </summary>
    public static Vector2 EffectiveSize(RectTransform rect)
    {
        if (rect == null) return Vector2.zero;
        Vector2 size = rect.rect.size;
        if (size.x <= 0.01f) size.x = Mathf.Max(LayoutUtility.GetPreferredWidth(rect), rect.sizeDelta.x);
        if (size.y <= 0.01f) size.y = Mathf.Max(LayoutUtility.GetPreferredHeight(rect), rect.sizeDelta.y);
        return size;
    }

    /// <summary>Ancho (en unidades del botón) de los extremos decorados izquierdo y derecho.</summary>
    public static Vector2 GetCapWidths(Image image)
    {
        if (image == null || image.sprite == null) return Vector2.zero;
        float refPpu = image.canvas != null ? image.canvas.referencePixelsPerUnit : 100f;
        float scale = refPpu / (Mathf.Max(0.01f, image.sprite.pixelsPerUnit) * Mathf.Max(0.01f, image.pixelsPerUnitMultiplier));
        Vector4 border = image.sprite.border;   // (izq, abajo, der, arriba)
        return new Vector2(border.x * scale, border.z * scale);
    }

    /// <summary>
    /// Coloca la etiqueta entre los extremos decorados:
    ///  1) fija el tamaño de letra deseado (proporcional al alto del botón),
    ///  2) ensancha el botón si el texto no cabe (opcional, hasta MaxButtonWidth),
    ///  3) añade el margen lateral para no tapar los glifos y activa Auto Size como red de seguridad.
    /// </summary>
    private static void FitLabelBetweenGlyphs(TMP_Text label, RectTransform buttonRect, Image image,
        UIThemeConfig cfg, Action<Object> onChanged)
    {
        if (label == null || buttonRect == null || image == null || cfg == null) return;

        Vector2 caps = GetCapWidths(image);
        if (caps == Vector2.zero) return;

        const float air = 4f;
        float buttonHeight = EffectiveSize(buttonRect).y;
        if (buttonHeight <= 0.01f) return;                   // tamaño aún desconocido: no tocar la etiqueta
        float vPad = buttonHeight * 0.14f;                   // la piedra tiene relieve arriba y abajo
        float innerHeight = buttonHeight - 2f * vPad;

        onChanged?.Invoke(label);

        // 1) Tamaño deseado: el que ya tenía (o su máximo si usaba Auto Size), limitado por el alto de la piedra.
        float baseSize = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
        float desired = Mathf.Clamp(Mathf.Min(baseSize, innerHeight * cfg.LabelSizeToHeight), 12f, 200f);

        // 2) Ensanchar el botón si hace falta (solo con anclas horizontales fijas).
        bool fixedX = Mathf.Approximately(buttonRect.anchorMin.x, buttonRect.anchorMax.x) && !IsLayoutControlled(buttonRect, 0);
        if (cfg.GrowButtonsToFitLabels && fixedX && !string.IsNullOrEmpty(label.text))
        {
            Vector4 savedMargin = label.margin;
            bool savedAuto = label.enableAutoSizing;
            float savedSize = label.fontSize;

            label.margin = Vector4.zero;
            label.enableAutoSizing = false;
            label.fontSize = desired;
            float textWidth = label.GetPreferredValues(label.text).x;

            label.margin = savedMargin;
            label.enableAutoSizing = savedAuto;
            label.fontSize = savedSize;

            float labelInsetL = LabelInset(label.rectTransform, buttonRect, left: true);
            float labelInsetR = LabelInset(label.rectTransform, buttonRect, left: false);
            float needed = textWidth + caps.x + caps.y + 2f * air + labelInsetL + labelInsetR;
            needed = Mathf.Min(needed, Mathf.Max(cfg.MaxButtonWidth, buttonRect.sizeDelta.x));
            if (buttonRect.sizeDelta.x < needed)
            {
                onChanged?.Invoke(buttonRect);
                buttonRect.sizeDelta = new Vector2(needed, buttonRect.sizeDelta.y);
            }
        }

        // 3) Margen para no tapar los glifos (descontando lo que la etiqueta ya está metida hacia dentro).
        float needLeft = Mathf.Max(0f, caps.x + air - LabelInset(label.rectTransform, buttonRect, left: true));
        float needRight = Mathf.Max(0f, caps.y + air - LabelInset(label.rectTransform, buttonRect, left: false));
        label.margin = new Vector4(needLeft, vPad, needRight, vPad);   // (izq, arriba, der, abajo)

        label.enableAutoSizing = true;
        label.fontSizeMax = desired;
        label.fontSizeMin = Mathf.Min(12f, desired);
        label.fontSize = desired;
    }

    /// <summary>
    /// Text legacy no tiene margen: se recorta su RectTransform (si está estirado) para dejar libres
    /// los extremos decorados y se activa Best Fit con el tamaño actual como máximo.
    /// </summary>
    private static void FitLegacyLabelBetweenGlyphs(Text label, RectTransform buttonRect, Image image, Action<Object> onChanged)
    {
        if (label == null || buttonRect == null || image == null) return;
        RectTransform labelRect = label.rectTransform;
        if (labelRect == null || labelRect == buttonRect || labelRect.parent != buttonRect) return;

        bool stretchedX = Mathf.Approximately(labelRect.anchorMin.x, 0f) && Mathf.Approximately(labelRect.anchorMax.x, 1f);
        if (!stretchedX) return;

        Vector2 caps = GetCapWidths(image);
        if (caps == Vector2.zero) return;

        const float air = 4f;
        onChanged?.Invoke(labelRect);
        labelRect.offsetMin = new Vector2(Mathf.Max(labelRect.offsetMin.x, caps.x + air), labelRect.offsetMin.y);
        labelRect.offsetMax = new Vector2(Mathf.Min(labelRect.offsetMax.x, -(caps.y + air)), labelRect.offsetMax.y);

        onChanged?.Invoke(label);
        if (!label.resizeTextForBestFit)
        {
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = Mathf.Min(12, label.fontSize);
            label.resizeTextForBestFit = true;
        }
    }

    /// <summary>Distancia entre el borde de la etiqueta y el del botón (positiva si la etiqueta está más adentro).</summary>
    private static float LabelInset(RectTransform labelRect, RectTransform buttonRect, bool left)
    {
        if (labelRect == null || buttonRect == null || labelRect == buttonRect) return 0f;
        Rect btn = buttonRect.rect;
        if (left)
        {
            Vector3 min = buttonRect.InverseTransformPoint(labelRect.TransformPoint(labelRect.rect.min));
            return min.x - btn.xMin;
        }
        Vector3 max = buttonRect.InverseTransformPoint(labelRect.TransformPoint(labelRect.rect.max));
        return btn.xMax - max.x;
    }

    /// <summary>
    /// ¿El tamaño de este RectTransform en un eje (0 = ancho, 1 = alto) lo decide un LayoutGroup del padre?
    /// En ese caso el tema NO cambia su tamaño (el LayoutGroup lo sobrescribiría y se "pelearían").
    /// </summary>
    public static bool IsLayoutControlled(RectTransform rect, int axis)
    {
        if (rect == null || rect.parent == null) return false;
        var group = rect.parent.GetComponent<HorizontalOrVerticalLayoutGroup>();
        if (group != null && group.enabled)
        {
            var ignore = rect.GetComponent<LayoutElement>();
            if (ignore != null && ignore.ignoreLayout) return false;
            return axis == 0 ? group.childControlWidth : group.childControlHeight;
        }
        var grid = rect.parent.GetComponent<GridLayoutGroup>();
        return grid != null && grid.enabled;
    }

    /// <summary>Agranda el RectTransform hasta el mínimo, solo en ejes con anclas fijas y sin LayoutGroup que lo controle.</summary>
    private static void EnsureMinSize(RectTransform rect, Vector2 min, Action<Object> onChanged)
    {
        if (rect == null) return;
        Vector2 size = rect.sizeDelta;
        bool fixedX = Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x) && !IsLayoutControlled(rect, 0);
        bool fixedY = Mathf.Approximately(rect.anchorMin.y, rect.anchorMax.y) && !IsLayoutControlled(rect, 1);
        Vector2 target = new Vector2(fixedX ? Mathf.Max(size.x, min.x) : size.x,
                                     fixedY ? Mathf.Max(size.y, min.y) : size.y);
        if (target == size) return;
        onChanged?.Invoke(rect);
        rect.sizeDelta = target;
    }
}
