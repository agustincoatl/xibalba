using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Xibalba > UI Maya > Construir escena de Controles / Créditos
///
/// Monta (o re-monta) las pantallas secundarias del menú con:
///   - Fondo limpio a pantalla completa (Assets/Art/UI/Backgrounds) con AspectRatioFitter "Envelope Parent":
///     cubre cualquier resolución sin deformarse (recorta un poco los bordes si el aspecto no es 16:9).
///   - Textos TextMeshPro con el rol "Label" del tema: Cinzel ExtraBold, dorado #F5E08E, contorno grueso y sombra.
///   - Botón REGRESAR = instancia del prefab Btn_Musgo_Maya (piedra 9-slice), conectado a
///     MenuSubSceneController.GoBack() (también Escape y botón Este del mando).
///
/// Todo con Undo y re-ejecutable: los objetos se buscan por nombre y se reutilizan.
/// Valores en unidades del Canvas de referencia 1920×1080, anclas en el centro (0.5, 0.5).
/// </summary>
public static class MayaSubScenesBuilder
{
    public const string ControlsScenePath = "Assets/Scenes/Menu options/Controlls.unity";
    public const string CreditsScenePath = "Assets/Scenes/Menu options/Credits.unity";
    public const string BackgroundsFolder = "Assets/Art/UI/Backgrounds";
    public const string BackButtonPrefabPath = "Assets/Art/Prefabs/UI/Btn_Musgo_Maya.prefab";
    public const string MainMenuScene = "Menu";

    private const string BackgroundName = "Fondo";
    private const string ContentName = "Contenido";
    private const string BackButtonName = "Regresar";

    /// <summary>Descripción de un bloque de texto: nombre, contenido, posición, tamaño y letra.</summary>
    private struct TextSpec
    {
        public string Name, Text;
        public Vector2 Pos, Size;
        public float FontSize, LineSpacing;

        public TextSpec(string name, string text, Vector2 pos, Vector2 size, float fontSize, float lineSpacing = 0f)
        {
            Name = name; Text = text; Pos = pos; Size = size; FontSize = fontSize; LineSpacing = lineSpacing;
        }
    }

    // ==================================================================
    // Diseño de cada escena (Canvas 1920×1080, anclas al centro)
    // ==================================================================

    // Controles: los tres villanos dejan libre una columna central de ~660 de ancho.
    private static readonly TextSpec[] ControlsTexts =
    {
        new TextSpec("Titulo", "CONTROLES", new Vector2(0f, 287f), new Vector2(560f, 80f), 56f),
        new TextSpec("Bloque_Movimiento",
            "MOVIMIENTO\nSALTO: BARRA ESPACIADORA\nDESPLAZAMIENTO: A Y D",
            new Vector2(0f, 118f), new Vector2(660f, 170f), 32f, 12f),
        new TextSpec("Bloque_Acciones",
            "ATAQUE CUERPO A CUERPO: J\nATAQUE ARROJADIZO: K\nCURACIÓN CON CONCENTRACIÓN: H\nCURACIÓN CONSUMIBLE: Q",
            new Vector2(0f, -135f), new Vector2(660f, 225f), 32f, 12f),
    };
    private static readonly Vector2 ControlsButtonPos = new Vector2(0f, -394f);

    // Créditos: bloque centrado sobre la silueta de la pirámide (bajo la cima, sobre las escalinatas).
    // De arriba abajo: título → integrantes → asignatura/docente → botón REGRESAR (y = -314, alto 72).
    private static readonly TextSpec[] CreditsTexts =
    {
        new TextSpec("Titulo", "CRÉDITOS", new Vector2(0f, 252f), new Vector2(560f, 80f), 56f),
        new TextSpec("Integrantes",
            "ANA LAURA AVENDAÑO FERNANDEZ\nLUIS FERNANDO CHULIM VEGA\nAGUSTIN COATL PEREZ\nANGEL MAURICIO PAT CANUL",
            new Vector2(0f, 60f), new Vector2(980f, 250f), 40f, 18f),
        new TextSpec("Asignatura",
            "ASIGNATURA: GRAFICACIÓN\nME. YESENIA CETINA MARRUFO",
            new Vector2(0f, -150f), new Vector2(900f, 100f), 32f, 12f),
    };
    private static readonly Vector2 CreditsButtonPos = new Vector2(0f, -314f);

    private static readonly Vector2 BackButtonSize = new Vector2(360f, 72f);
    private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // ==================================================================
    // Menús
    // ==================================================================

    [MenuItem("Xibalba/UI Maya/Construir escena de Controles", priority = 50)]
    public static void BuildControlsMenu() => BuildFromMenu(ControlsScenePath, "fondo_controles.png", ControlsTexts, ControlsButtonPos);

    [MenuItem("Xibalba/UI Maya/Construir escena de Créditos", priority = 51)]
    public static void BuildCreditsMenu() => BuildFromMenu(CreditsScenePath, "fondo_creditos.png", CreditsTexts, CreditsButtonPos);

    private static void BuildFromMenu(string scenePath, string background, TextSpec[] texts, Vector2 buttonPos)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        if (Build(scene, background, texts, buttonPos, out string report))
            Debug.Log("[UI Maya] " + report + " Revisa y guarda la escena (Ctrl+S).");
        else
            EditorUtility.DisplayDialog("Construir escena", report, "OK");
    }

    /// <summary>Construye Controles en una escena ya abierta (para automatizar).</summary>
    public static bool BuildControls(Scene scene, out string report) =>
        Build(scene, "fondo_controles.png", ControlsTexts, ControlsButtonPos, out report);

    /// <summary>Construye Créditos en una escena ya abierta (para automatizar).</summary>
    public static bool BuildCredits(Scene scene, out string report) =>
        Build(scene, "fondo_creditos.png", CreditsTexts, CreditsButtonPos, out report);

    // ==================================================================
    // Construcción
    // ==================================================================

    private static bool Build(Scene scene, string backgroundFile, TextSpec[] texts, Vector2 buttonPos, out string report)
    {
        report = "";
        if (!scene.IsValid() || !scene.isLoaded) { report = "La escena no está abierta."; return false; }

        UIThemeConfig cfg = AssetDatabase.LoadAssetAtPath<UIThemeConfig>(ApplyMayaUITheme.ConfigAssetPath);
        if (cfg == null) { report = "Falta " + ApplyMayaUITheme.ConfigAssetPath + " (Xibalba > UI Maya > Configurar assets)."; return false; }

        Sprite background = ConfigureBackground(BackgroundsFolder + "/" + backgroundFile);
        if (background == null) { report = "No se encontró el fondo " + BackgroundsFolder + "/" + backgroundFile; return false; }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BackButtonPrefabPath);
        if (prefab == null) { report = "Falta el prefab " + BackButtonPrefabPath; return false; }

        Canvas canvas = FindMainCanvas(scene);
        if (canvas == null) { report = "No hay un Canvas en " + scene.path; return false; }

        Undo.SetCurrentGroupName("Construir pantalla maya");
        int undoGroup = Undo.GetCurrentGroup();

        // --- Canvas Scaler: 1920×1080, mezcla ancho/alto
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = Undo.AddComponent<CanvasScaler>(canvas.gameObject);
        Undo.RecordObject(scaler, "Canvas Scaler");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // --- Fondo con AspectRatioFitter (Envelope Parent = cubre sin deformar)
        RectTransform bg = GetOrCreateChild(canvas.transform, BackgroundName, typeof(Image), typeof(AspectRatioFitter));
        bg.SetSiblingIndex(0);
        var bgImage = bg.GetComponent<Image>();
        Undo.RecordObject(bgImage, "Fondo");
        bgImage.sprite = background;
        bgImage.type = Image.Type.Simple;
        bgImage.preserveAspect = false;
        bgImage.color = Color.white;
        bgImage.raycastTarget = false;
        var fitter = bg.GetComponent<AspectRatioFitter>();
        Undo.RecordObject(fitter, "Fondo");
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = background.rect.width / background.rect.height;

        // --- Fondo antiguo (objeto "Menu" con MenuSystem): se conserva el objeto, solo se oculta su imagen
        Transform legacyMenu = canvas.transform.Find("Menu");
        if (legacyMenu != null && legacyMenu.TryGetComponent(out Image legacyImage) && legacyImage.enabled)
        {
            Undo.RecordObject(legacyImage, "Ocultar fondo antiguo");
            legacyImage.enabled = false;
        }

        // --- Elementos antiguos reemplazados (texto plano y botón gris con MenuSystem.Regresar)
        RemoveLegacyUI(canvas.transform);

        // --- Contenedor con el tema en rol Label (estilo grabado) y el controlador de navegación
        RectTransform content = GetOrCreateChild(canvas.transform, ContentName, typeof(MayaUIApplier), typeof(MenuSubSceneController));
        content.SetSiblingIndex(1);
        Undo.RecordObject(content, "Contenido");
        content.anchorMin = Vector2.zero;
        content.anchorMax = Vector2.one;
        content.offsetMin = content.offsetMax = Vector2.zero;
        content.localScale = Vector3.one;

        var applier = content.GetComponent<MayaUIApplier>();
        var applierSO = new SerializedObject(applier);
        applierSO.FindProperty("role").enumValueIndex = (int)ThemeFontRole.Label;
        applierSO.FindProperty("styleTexts").boolValue = true;
        applierSO.FindProperty("styleButtons").boolValue = true;
        applierSO.ApplyModifiedProperties();

        // --- Textos
        foreach (TextSpec spec in texts) CreateOrUpdateText(content, spec, cfg);

        // --- Botón REGRESAR (prefab de piedra) conectado al controlador
        Button back = CreateOrUpdateBackButton(content, prefab, buttonPos);
        var controller = content.GetComponent<MenuSubSceneController>();
        var controllerSO = new SerializedObject(controller);
        controllerSO.FindProperty("targetScene").stringValue = MainMenuScene;
        controllerSO.FindProperty("backButton").objectReferenceValue = back;
        controllerSO.ApplyModifiedProperties();

        Undo.RecordObject(back, "OnClick Regresar");
        for (int i = back.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            UnityEventTools.RemovePersistentListener(back.onClick, i);
        UnityEventTools.AddPersistentListener(back.onClick, controller.GoBack);
        PrefabUtility.RecordPrefabInstancePropertyModifications(back);

        // --- Aplicar el tema ya en Modo Edición
        applier.ApplyInEditor();
        foreach (MayaUIApplier a in content.GetComponentsInChildren<MayaUIApplier>(true)) if (a != applier) a.ApplyInEditor();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        report = $"Pantalla construida en {scene.path} (fondo {background.name}, {texts.Length} textos, botón → '{MainMenuScene}').";
        return true;
    }

    // ==================================================================
    // Ayudantes
    // ==================================================================

    /// <summary>Importa el fondo como Sprite (2D and UI) con filtro bilineal (es ilustración, no pixel art).</summary>
    public static Sprite ConfigureBackground(string path)
    {
        if (!File.Exists(path)) return null;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return null;

        bool dirty = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                     importer.mipmapEnabled || importer.filterMode != FilterMode.Bilinear || importer.maxTextureSize != 2048 ||
                     importer.textureCompression != TextureImporterCompression.CompressedHQ || importer.wrapMode != TextureWrapMode.Clamp;
        if (dirty)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>Canvas raíz principal: el que tiene más hijos (las escenas traen a veces un Canvas vacío extra).</summary>
    private static Canvas FindMainCanvas(Scene scene)
    {
        return scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<Canvas>(true))
            .Where(c => c.transform.parent == null || c.transform.parent.GetComponentInParent<Canvas>(true) == null)
            .OrderByDescending(c => c.transform.childCount)
            .FirstOrDefault();
    }

    private static RectTransform GetOrCreateChild(Transform parent, string name, params System.Type[] components)
    {
        Transform existing = parent.Find(name);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
            foreach (System.Type type in components)
                if (go.GetComponent(type) == null) Undo.AddComponent(go, type);
        }
        else
        {
            go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Crear " + name);
            Undo.SetTransformParent(go.transform, parent, "Crear " + name);
            go.layer = parent.gameObject.layer;
            ((RectTransform)go.transform).localScale = Vector3.one;
            foreach (System.Type type in components) Undo.AddComponent(go, type);
        }
        return (RectTransform)go.transform;
    }

    /// <summary>Elimina el texto plano y el botón gris antiguos (los reemplazan los nuevos).</summary>
    private static void RemoveLegacyUI(Transform canvas)
    {
        foreach (Transform child in canvas.Cast<Transform>().ToArray())
        {
            if (child.name == BackgroundName || child.name == ContentName) continue;

            // Textos sueltos con la fuente por defecto ("Text", "Texto")
            if (child.TryGetComponent(out TMP_Text oldText) && child.GetComponent<Button>() == null &&
                oldText.font != null && oldText.font.name.StartsWith("LiberationSans"))
                Undo.DestroyObjectImmediate(child.gameObject);
        }

        // Botón "Regresar" antiguo (hijo de "Menu", sprite UISprite, OnClick → MenuSystem.Regresar)
        foreach (Button button in canvas.GetComponentsInChildren<Button>(true).ToArray())
        {
            if (button == null || button.transform.parent == null || button.transform.parent.name == ContentName) continue;
            bool usesMenuSystem = Enumerable.Range(0, button.onClick.GetPersistentEventCount())
                .Any(i => button.onClick.GetPersistentTarget(i) is MenuSystem);
            if (usesMenuSystem) Undo.DestroyObjectImmediate(button.gameObject);
        }
    }

    private static void CreateOrUpdateText(RectTransform content, TextSpec spec, UIThemeConfig cfg)
    {
        RectTransform rect = GetOrCreateChild(content, spec.Name, typeof(TextMeshProUGUI));
        var text = rect.GetComponent<TextMeshProUGUI>();
        Undo.RecordObject(rect, "Texto " + spec.Name);
        Undo.RecordObject(text, "Texto " + spec.Name);

        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = spec.Pos;
        rect.sizeDelta = spec.Size;
        rect.localScale = Vector3.one;

        text.text = spec.Text;
        if (cfg.ButtonLabelFont != null) text.font = cfg.ButtonLabelFont;
        Material material = cfg.GetLabelMaterialFor(cfg.ButtonLabelFont);
        if (material != null) text.fontSharedMaterial = material;
        text.color = cfg.TextColor;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.lineSpacing = spec.LineSpacing;
        text.enableAutoSizing = true;          // si una línea no cabe en el ancho, la letra baja (nunca se sale)
        text.fontSizeMax = spec.FontSize;
        text.fontSizeMin = Mathf.Min(18f, spec.FontSize);
        text.fontSize = spec.FontSize;
        text.raycastTarget = false;
    }

    private static Button CreateOrUpdateBackButton(RectTransform content, GameObject prefab, Vector2 pos)
    {
        Transform existing = content.Find(BackButtonName);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, content);
            Undo.RegisterCreatedObjectUndo(go, "Crear botón Regresar");
            go.name = BackButtonName;
        }

        var rect = (RectTransform)go.transform;
        Undo.RecordObject(rect, "Botón Regresar");
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = BackButtonSize;
        rect.localScale = Vector3.one;

        TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            Undo.RecordObject(label, "Texto Regresar");
            label.text = "REGRESAR";
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
        if (label != null) PrefabUtility.RecordPrefabInstancePropertyModifications(label);
        return go.GetComponent<Button>();
    }
}
