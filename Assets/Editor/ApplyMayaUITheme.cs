using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// Panel de Editor: Xibalba > UI Maya > Panel del tema.
///
/// Flujo (lo hace UNA persona y sube el resultado a Git):
///   1. Config            Assets/Resources/UIThemeConfig.asset
///   2. Sprites           Assets/Art/UI/Botones/boton_maya_*.png → Point, sin compresión, bordes 9-slice
///   3. Fuentes           TMP_FontAsset ESTÁTICOS (Cinzel, Cinzel ExtraBold, Caesar Dressing)
///   4. Materiales        contorno general + etiqueta de botón (contorno grueso + sombra)
///   5. Prefabs           Assets/Art/Prefabs/UI/Btn_Base_Maya + Btn_{Variante}_Maya (Prefab Variants)
///   6. (Opcional)        aplicar de forma permanente a menús/prefabs existentes
/// Los pasos 1–5 solo crean/actualizan assets: NO tocan ninguna escena.
/// </summary>
public class ApplyMayaUITheme : EditorWindow
{
    public const string ConfigAssetPath = "Assets/Resources/" + UIThemeConfig.ResourcesPath + ".asset";
    public const string ButtonsFolder = "Assets/Art/UI/Botones";
    public const string PrefabsFolder = "Assets/Art/Prefabs/UI";
    public const string BasePrefabPath = PrefabsFolder + "/Btn_Base_Maya.prefab";
    public const string ButtonLabelFontPath = "Assets/Art/Fonts/Cinzel/Cinzel-ExtraBold.ttf";

    /// <summary>Variantes por defecto: id, archivo y bordes 9-slice (izq, abajo, der, arriba) en píxeles.</summary>
    private static readonly (string id, string file, Vector4 border, string prefabLabel)[] DefaultVariants =
    {
        ("gris",    "boton_maya_gris.png",    new Vector4(61, 22, 51, 22), "Play"),
        ("marron",  "boton_maya_marron.png",  new Vector4(26, 19, 26, 19), "Controles"),
        ("jade",    "boton_maya_jade.png",    new Vector4(38, 21, 36, 21), "Créditos"),
        ("musgo",   "boton_maya_musgo.png",   new Vector4(54, 20, 54, 20), "Salir"),
        ("clasico", "boton_maya_clasico.png", new Vector4(14, 10, 14, 10), "Botón"),
    };

    /// <summary>Menús que se actualizan con el paso 6.</summary>
    public static readonly string[] MenuScenes =
    {
        "Assets/Scenes/Menu options/Menu.unity",
        "Assets/Scenes/Level-01/Start.unity",
        "Assets/Scenes/Menu options/Controlls.unity",
        "Assets/Scenes/Menu options/Credits.unity"
    };

    [SerializeField] private UIThemeConfig config;
    private Vector2 scroll;

    // ==================================================================
    // Menús
    // ==================================================================

    [MenuItem("Xibalba/UI Maya/Panel del tema", priority = 0)]
    public static void Open()
    {
        var window = GetWindow<ApplyMayaUITheme>("UI Maya");
        window.config = LoadOrCreateConfig(false);
        window.minSize = new Vector2(460f, 480f);
    }

    [MenuItem("Xibalba/UI Maya/Configurar assets (pasos 1-5)", priority = 10)]
    public static void SetupAllMenu() => SetupAll(overwritePrefabs: false);

    [MenuItem("Xibalba/UI Maya/Analizar proyecto", priority = 20)]
    private static void AnalyzeMenu() => Analyze(LoadOrCreateConfig(false));

    [MenuItem("Xibalba/UI Maya/Preparar escena abierta (ver tema sin Play)", priority = 30)]
    private static void PrepareOpenSceneMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        int added = PrepareSceneForEditPreview(scene);
        Debug.Log($"[UI Maya] {scene.path}: MayaUIApplier añadido a {added} Canvas. Guarda la escena (Ctrl+S) para conservarlo.");
    }

    /// <summary>
    /// Añade (con Undo) un MayaUIApplier a cada Canvas raíz de la escena que no tenga uno y lo aplica
    /// en Modo Edición. Desde entonces la escena se ve con el tema sin darle Play.
    /// </summary>
    public static int PrepareSceneForEditPreview(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return 0;
        int added = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                // Solo Canvas raíz (sin otro Canvas por encima).
                if (canvas.transform.parent != null && canvas.transform.parent.GetComponentInParent<Canvas>(true) != null) continue;
                // Canvas vacíos (sin textos ni imágenes): no hace falta el applier.
                if (canvas.GetComponentsInChildren<Graphic>(true).Length == 0) continue;

                MayaUIApplier applier = canvas.GetComponent<MayaUIApplier>();
                if (applier == null)
                {
                    applier = Undo.AddComponent<MayaUIApplier>(canvas.gameObject);
                    added++;
                }
                applier.ApplyInEditor();
            }
        }
        if (added > 0) EditorSceneManager.MarkSceneDirty(scene);
        return added;
    }

    // ==================================================================
    // Ventana
    // ==================================================================

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("1. Configuración central", EditorStyles.boldLabel);
        config = (UIThemeConfig)EditorGUILayout.ObjectField("UI Theme Config", config, typeof(UIThemeConfig), false);
        if (config == null)
        {
            EditorGUILayout.HelpBox("No hay UIThemeConfig. Se creará en " + ConfigAssetPath, MessageType.Warning);
            if (GUILayout.Button("Crear UIThemeConfig")) config = LoadOrCreateConfig(true);
            EditorGUILayout.EndScrollView();
            return;
        }
        if (AssetDatabase.GetAssetPath(config) != ConfigAssetPath)
            EditorGUILayout.HelpBox("El juego carga SOLO " + ConfigAssetPath + ". Este asset está en otra ruta.", MessageType.Warning);
        if (GUILayout.Button("Restablecer colores de botón y tamaño mínimo por defecto")) ResetButtonDefaults(config);

        Section("2. Sprites de piedra", "Registra las variantes (gris, marrón, jade, musgo, clásico) de " + ButtonsFolder +
                                        " y escribe sus bordes 9-slice desde el config.");
        if (GUILayout.Button("Configurar sprites y variantes")) ConfigureVariantSprites(config);

        Section("3. Fuentes", "TMP_FontAsset estáticos para texto, títulos y etiquetas de botón.");
        if (GUILayout.Button("Generar TMP Font Assets")) GenerateFontAssets(config);
        if (GUILayout.Button("Usar Body Font como fuente por defecto de TMP")) SetAsTmpDefault(config);

        Section("4. Materiales", "Contorno general y estilo de etiqueta (contorno grueso + sombra) con los valores del config.");
        if (GUILayout.Button("Generar / actualizar materiales")) GenerateMaterials(config);

        Section("5. Prefabs", "Btn_Base_Maya (variante por nombre/texto) y un Prefab Variant por cada variante.");
        if (GUILayout.Button("Crear / actualizar prefabs") &&
            EditorUtility.DisplayDialog("Prefabs", "Se sobrescribirá el contenido de los prefabs Btn_*_Maya (los GUID se conservan). ¿Continuar?", "Sí", "Cancelar"))
            CreatePrefabs(config, overwrite: true);

        Section("Revisión", null);
        if (GUILayout.Button("Analizar escenas (solo lectura)")) Analyze(config);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("6. Aplicación permanente (opcional)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("NO hace falta para ver el tema en el juego: GameTheme lo aplica al cargar cada escena.\n" +
                                "Esto modifica archivos .unity/.prefab: hazlo UNA persona, con el equipo sin cambios " +
                                "pendientes en esas escenas, y súbelo en un commit aparte.", MessageType.Warning);
        if (GUILayout.Button("Preparar escena abierta (ver el tema sin Play)")) PrepareOpenSceneMenu();
        if (GUILayout.Button("Aplicar a menús (Menu, Start, Controlls, Credits)") &&
            EditorUtility.DisplayDialog("Aplicar a menús", "Se abrirán y guardarán:\n\n" + string.Join("\n", MenuScenes) + "\n\n¿Continuar?", "Sí", "Cancelar"))
            ApplyToScenes(config, MenuScenes);
        if (GUILayout.Button("Aplicar a prefabs del proyecto") &&
            EditorUtility.DisplayDialog("Aplicar a prefabs", "Se guardarán los prefabs con UI modificada. ¿Continuar?", "Sí", "Cancelar"))
            ApplyToPrefabs(config);

        EditorGUILayout.EndScrollView();
    }

    private static void Section(string title, string help)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        if (!string.IsNullOrEmpty(help)) EditorGUILayout.HelpBox(help, MessageType.Info);
    }

    // ==================================================================
    // Todo junto (sin escenas)
    // ==================================================================

    /// <summary>Ejecuta los pasos 1–5. No modifica ninguna escena.</summary>
    public static UIThemeConfig SetupAll(bool overwritePrefabs)
    {
        UIThemeConfig cfg = LoadOrCreateConfig(true);
        if (cfg == null) return null;

        ConfigureVariantSprites(cfg);
        GenerateFontAssets(cfg);
        GenerateMaterials(cfg);
        CreatePrefabs(cfg, overwritePrefabs);
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Maya] Configuración de assets completada.");
        return cfg;
    }

    // ==================================================================
    // 1. Config
    // ==================================================================

    public static UIThemeConfig LoadOrCreateConfig(bool createIfMissing)
    {
        var cfg = AssetDatabase.LoadAssetAtPath<UIThemeConfig>(ConfigAssetPath);
        if (cfg != null || !createIfMissing) return cfg;

        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        cfg = CreateInstance<UIThemeConfig>();
        AssetDatabase.CreateAsset(cfg, ConfigAssetPath);
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Maya] Creado " + ConfigAssetPath);
        return cfg;
    }

    private static void SetConfigReference(UIThemeConfig cfg, string field, Object value)
    {
        if (cfg == null) return;
        var so = new SerializedObject(cfg);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) { Debug.LogError("[UI Maya] UIThemeConfig no tiene el campo " + field); return; }
        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(cfg);
    }

    /// <summary>Escribe en el asset los colores (Normal/Highlighted/Pressed…) y el tamaño mínimo por defecto.</summary>
    public static void ResetButtonDefaults(UIThemeConfig cfg)
    {
        if (cfg == null) return;
        var so = new SerializedObject(cfg);
        ColorBlock cb = UIThemeConfig.DefaultButtonColors();
        SerializedProperty colors = so.FindProperty("buttonColors");
        if (colors != null)
        {
            colors.FindPropertyRelative("m_NormalColor").colorValue = cb.normalColor;
            colors.FindPropertyRelative("m_HighlightedColor").colorValue = cb.highlightedColor;
            colors.FindPropertyRelative("m_PressedColor").colorValue = cb.pressedColor;
            colors.FindPropertyRelative("m_SelectedColor").colorValue = cb.selectedColor;
            colors.FindPropertyRelative("m_DisabledColor").colorValue = cb.disabledColor;
            colors.FindPropertyRelative("m_ColorMultiplier").floatValue = cb.colorMultiplier;
            colors.FindPropertyRelative("m_FadeDuration").floatValue = cb.fadeDuration;
        }
        SerializedProperty min = so.FindProperty("minButtonSize");
        if (min != null) min.vector2Value = new Vector2(240f, 56f);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Maya] Colores y tamaño mínimo restablecidos.");
    }

    // ==================================================================
    // 2. Sprites y variantes
    // ==================================================================

    /// <summary>
    /// Registra en el config las variantes que falten (con bordes por defecto) y configura la importación
    /// de cada sprite usando el borde guardado en el config (equivale a las líneas verdes del Sprite Editor).
    /// </summary>
    public static void ConfigureVariantSprites(UIThemeConfig cfg)
    {
        if (cfg == null) return;

        var so = new SerializedObject(cfg);
        SerializedProperty list = so.FindProperty("buttonVariants");
        if (list == null) { Debug.LogError("[UI Maya] UIThemeConfig no tiene buttonVariants."); return; }

        // a) Añadir variantes por defecto que falten (si el PNG existe)
        foreach (var def in DefaultVariants)
        {
            string path = ButtonsFolder + "/" + def.file;
            if (!File.Exists(path) || cfg.GetVariant(def.id) != null) continue;

            int i = list.arraySize;
            list.InsertArrayElementAtIndex(i);
            SerializedProperty el = list.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("id").stringValue = def.id;
            el.FindPropertyRelative("spriteBorder").vector4Value = def.border;
            el.FindPropertyRelative("sprite").objectReferenceValue = null;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // b) Configurar la importación de cada sprite con el borde del config
        so.Update();
        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty el = list.GetArrayElementAtIndex(i);
            string id = el.FindPropertyRelative("id").stringValue;
            var sprite = el.FindPropertyRelative("sprite").objectReferenceValue as Sprite;
            string path = sprite != null ? AssetDatabase.GetAssetPath(sprite) : ButtonsFolder + "/boton_maya_" + id + ".png";
            if (!File.Exists(path)) { Debug.LogWarning("[UI Maya] Variante '" + id + "': no existe " + path); continue; }

            Sprite configured = ConfigureSpriteImport(path, el.FindPropertyRelative("spriteBorder").vector4Value);
            el.FindPropertyRelative("sprite").objectReferenceValue = configured;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Maya] Variantes configuradas: " + string.Join(", ", cfg.ButtonVariants.Select(v => v.id)));
    }

    /// <summary>Sprite (2D and UI), Single, Point, sin compresión ni mipmaps, con bordes 9-slice.</summary>
    public static Sprite ConfigureSpriteImport(string path, Vector4 border)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) { Debug.LogError("[UI Maya] No es una textura: " + path); return null; }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.spriteBorder = border;   // (izq, abajo, der, arriba)
        importer.SaveAndReimport();

        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) Debug.LogError("[UI Maya] No se pudo cargar el sprite de " + path);
        return sprite;
    }

    // ==================================================================
    // 3. Fuentes TMP estáticas
    // ==================================================================

    /// <summary>Genera (si faltan) los TMP_FontAsset de Body, Title y etiqueta de botón.</summary>
    public static void GenerateFontAssets(UIThemeConfig cfg)
    {
        if (cfg == null) return;

        if (cfg.BodySourceFont != null) SetConfigReference(cfg, "bodyFont", CreateStaticFontAsset(cfg.BodySourceFont, cfg));
        if (cfg.TitleSourceFont != null) SetConfigReference(cfg, "titleFont", CreateStaticFontAsset(cfg.TitleSourceFont, cfg));

        // Fuente gruesa de botones: si no está asignada, se usa Cinzel ExtraBold si existe.
        var so = new SerializedObject(cfg);
        var labelSource = so.FindProperty("buttonLabelSourceFont").objectReferenceValue as Font;
        if (labelSource == null)
        {
            labelSource = AssetDatabase.LoadAssetAtPath<Font>(ButtonLabelFontPath);
            if (labelSource != null) SetConfigReference(cfg, "buttonLabelSourceFont", labelSource);
        }
        if (labelSource != null) SetConfigReference(cfg, "buttonLabelFont", CreateStaticFontAsset(labelSource, cfg));

        AssetDatabase.SaveAssets();
    }

    /// <summary>
    /// Crea "&lt;Fuente&gt; SDF.asset" junto al .ttf. Si ya existe lo reutiliza (conserva GUID y referencias).
    /// </summary>
    public static TMP_FontAsset CreateStaticFontAsset(Font source, UIThemeConfig cfg)
    {
        if (source == null || cfg == null) return null;

        string sourcePath = AssetDatabase.GetAssetPath(source);
        if (string.IsNullOrEmpty(sourcePath)) { Debug.LogError("[UI Maya] La fuente no es un asset del proyecto."); return null; }

        string assetPath = Path.GetDirectoryName(sourcePath)?.Replace('\\', '/') + "/" + source.name + " SDF.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (existing != null) return existing;

        TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(source, cfg.SamplingPointSize, cfg.AtlasPadding,
            GlyphRenderMode.SDFAA, cfg.AtlasSize, cfg.AtlasSize, AtlasPopulationMode.Dynamic, false);
        if (fontAsset == null) { Debug.LogError("[UI Maya] No se pudo crear el font asset de " + source.name); return null; }

        fontAsset.name = source.name + " SDF";
        AssetDatabase.CreateAsset(fontAsset, assetPath);

        // Atlas y material como sub-assets (si no, se pierden al reiniciar Unity).
        if (fontAsset.atlasTextures != null && fontAsset.atlasTextures.Length > 0 && fontAsset.atlasTextures[0] != null)
        {
            fontAsset.atlasTextures[0].name = fontAsset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
        }
        if (fontAsset.material != null)
        {
            fontAsset.material.name = fontAsset.name + " Material";
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        }

        // Hornear ASCII + español y congelar el atlas: el .asset no cambia al jugar (sin ruido en Git).
        if (!fontAsset.TryAddCharacters(cfg.CharacterSet, out string missing) && !string.IsNullOrEmpty(missing))
            Debug.LogWarning("[UI Maya] " + source.name + " no tiene (o no cupieron): " + missing);
        fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;

        TMP_FontAsset fallback = FindFontAsset("LiberationSans SDF");
        if (fallback != null && fallback != fontAsset)
        {
            if (fontAsset.fallbackFontAssetTable == null) fontAsset.fallbackFontAssetTable = new List<TMP_FontAsset>();
            if (!fontAsset.fallbackFontAssetTable.Contains(fallback)) fontAsset.fallbackFontAssetTable.Add(fallback);
        }

        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(assetPath);
        Debug.Log("[UI Maya] Generado " + assetPath + " (" + fontAsset.characterTable.Count + " caracteres).");
        return fontAsset;
    }

    private static TMP_FontAsset FindFontAsset(string assetName)
    {
        foreach (string guid in AssetDatabase.FindAssets(assetName + " t:TMP_FontAsset"))
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (fa != null && fa.name == assetName) return fa;
        }
        return null;
    }

    /// <summary>Asigna Body Font como fuente por defecto en TMP Settings (afecta a textos NUEVOS).</summary>
    public static void SetAsTmpDefault(UIThemeConfig cfg)
    {
        if (cfg == null || cfg.BodyFont == null) { Debug.LogWarning("[UI Maya] Genera Body Font primero."); return; }
        TMP_Settings settings = TMP_Settings.instance;
        if (settings == null) { Debug.LogError("[UI Maya] No se encontró TMP Settings."); return; }

        var so = new SerializedObject(settings);
        SerializedProperty prop = so.FindProperty("m_defaultFontAsset");
        if (prop == null) { Debug.LogError("[UI Maya] TMP Settings no tiene m_defaultFontAsset."); return; }
        prop.objectReferenceValue = cfg.BodyFont;
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
    }

    // ==================================================================
    // 4. Materiales
    // ==================================================================

    /// <summary>Crea/actualiza "&lt;Fuente&gt; SDF Contorno.mat" (general) y "&lt;Fuente&gt; SDF Boton.mat" (etiquetas).</summary>
    public static void GenerateMaterials(UIThemeConfig cfg)
    {
        if (cfg == null) return;
        SetConfigReference(cfg, "bodyOutlineMaterial",
            CreateOrUpdateMaterial(cfg.BodyFont, " Contorno", m => GameTheme.ConfigureOutlineMaterial(m, cfg)));
        if (cfg.TitleFont != null && cfg.TitleFont != cfg.BodyFont)
            SetConfigReference(cfg, "titleOutlineMaterial",
                CreateOrUpdateMaterial(cfg.TitleFont, " Contorno", m => GameTheme.ConfigureOutlineMaterial(m, cfg)));
        SetConfigReference(cfg, "buttonLabelMaterial",
            CreateOrUpdateMaterial(cfg.ButtonLabelFont, " Boton", m => GameTheme.ConfigureLabelMaterial(m, cfg)));
        AssetDatabase.SaveAssets();
    }

    private static Material CreateOrUpdateMaterial(TMP_FontAsset font, string suffix, System.Action<Material> configure)
    {
        if (font == null || font.material == null) return null;

        string fontPath = AssetDatabase.GetAssetPath(font);
        string matPath = Path.GetDirectoryName(fontPath)?.Replace('\\', '/') + "/" + font.name + suffix + ".mat";

        Material material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (material == null)
        {
            material = new Material(font.material) { name = font.name + suffix };
            AssetDatabase.CreateAsset(material, matPath);
        }
        else
        {
            // Re-sincronizar con el material base (atlas, shader) y reajustar: el GUID se conserva.
            material.shader = font.material.shader;
            material.CopyPropertiesFromMaterial(font.material);
        }

        configure(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ==================================================================
    // 5. Prefabs
    // ==================================================================

    /// <summary>
    /// Btn_Base_Maya (260×60 · Image Sliced · Button · MayaUIApplier sin variante = reglas)
    ///   └─ Texto (TextMeshProUGUI con fuente gruesa, dorado, contorno y sombra)
    /// + Btn_Gris_Maya, Btn_Marron_Maya, Btn_Jade_Maya, Btn_Musgo_Maya… como PREFAB VARIANTS del base:
    ///   si se cambia el base, todos heredan el cambio.
    /// </summary>
    public static void CreatePrefabs(UIThemeConfig cfg, bool overwrite)
    {
        if (cfg == null) return;
        EnsureFolder(PrefabsFolder);

        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (basePrefab == null || overwrite) basePrefab = CreateBasePrefab(cfg);
        if (basePrefab == null) return;

        foreach (MayaButtonVariant variant in cfg.ButtonVariants)
        {
            if (variant == null || variant.sprite == null || string.IsNullOrEmpty(variant.id)) continue;

            string path = PrefabsFolder + "/Btn_" + Capitalize(variant.id) + "_Maya.prefab";
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) continue;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                instance.name = Path.GetFileNameWithoutExtension(path);

                var applier = instance.GetComponent<MayaUIApplier>();
                if (applier != null)
                {
                    var so = new SerializedObject(applier);
                    so.FindProperty("buttonVariant").stringValue = variant.id;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var image = instance.GetComponent<Image>();
                if (image != null)
                {
                    image.sprite = variant.sprite;
                    image.pixelsPerUnitMultiplier = PrefabMultiplier(variant.sprite, (RectTransform)instance.transform, cfg);
                }

                var label = instance.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    label.text = DefaultVariants.FirstOrDefault(d => d.id == variant.id).prefabLabel ?? "Botón";
                    FitPrefabLabel(label, image);
                }

                PrefabUtility.SaveAsPrefabAsset(instance, path);   // instancia conectada → se guarda como Prefab Variant
                Debug.Log("[UI Maya] Prefab variant: " + path);
            }
            finally
            {
                DestroyImmediate(instance);
            }
        }
        AssetDatabase.SaveAssets();
    }

    private static GameObject CreateBasePrefab(UIThemeConfig cfg)
    {
        MayaButtonVariant variant = cfg.ResolveVariant(null, "", "");
        var root = new GameObject("Btn_Base_Maya", typeof(RectTransform), typeof(Image), typeof(Button), typeof(MayaUIApplier));
        try
        {
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(260f, 60f);

            var image = root.GetComponent<Image>();
            image.sprite = variant != null ? variant.sprite : null;
            image.type = cfg.ButtonImageType;
            image.color = cfg.ButtonImageColor;
            image.pixelsPerUnitMultiplier = PrefabMultiplier(image.sprite, rect, cfg);

            var button = root.GetComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = cfg.ButtonColors;

            var labelGO = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGO.transform.SetParent(root.transform, false);
            var labelRect = (RectTransform)labelGO.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var label = labelGO.GetComponent<TextMeshProUGUI>();
            label.text = "Botón";
            if (cfg.ButtonLabelFont != null) label.font = cfg.ButtonLabelFont;
            Material material = cfg.GetLabelMaterialFor(cfg.ButtonLabelFont);
            if (material != null) label.fontSharedMaterial = material;
            label.color = cfg.TextColor;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 34f;
            label.fontSize = 30f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;   // el clic lo recibe la piedra, no el texto
            FitPrefabLabel(label, image);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BasePrefabPath, out bool ok);
            Debug.Log(ok ? "[UI Maya] Prefab base: " + BasePrefabPath : "[UI Maya] Error al guardar " + BasePrefabPath);
            return prefab;
        }
        finally
        {
            DestroyImmediate(root);
        }
    }

    /// <summary>Multiplicador para que el sprite ocupe la altura del prefab (Canvas de referencia: 100 PPU).</summary>
    private static float PrefabMultiplier(Sprite sprite, RectTransform rect, UIThemeConfig cfg)
    {
        if (sprite == null || rect == null || cfg.ScaleMode == ButtonSpriteScaleMode.FixedMultiplier)
            return cfg.FixedPixelsPerUnitMultiplier;
        return sprite.rect.height * 100f / (Mathf.Max(0.01f, sprite.pixelsPerUnit) * Mathf.Max(1f, rect.sizeDelta.y));
    }

    /// <summary>Margen de la etiqueta del prefab para no tapar los glifos (mismo cálculo que en runtime).</summary>
    private static void FitPrefabLabel(TMP_Text label, Image image)
    {
        if (label == null || image == null || image.sprite == null) return;
        Vector2 caps = GameTheme.GetCapWidths(image);
        float h = ((RectTransform)image.transform).sizeDelta.y;
        label.margin = new Vector4(caps.x + 4f, h * 0.14f, caps.y + 4f, h * 0.14f);
    }

    private static string Capitalize(string s) =>
        string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    private static void EnsureFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    // ==================================================================
    // Análisis (solo lectura)
    // ==================================================================

    public static void Analyze(UIThemeConfig cfg)
    {
        var report = new System.Text.StringBuilder("[UI Maya] Análisis\n");
        foreach (string path in EditorBuildSettings.scenes.Where(s => s != null && s.enabled).Select(s => s.path))
        {
            string yaml = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            int tmp = Count(yaml, "m_fontAsset: {fileID:");
            int legacy = Count(yaml, "m_FontData:");
            int buttons = Count(yaml, "m_OnClick:");
            if (tmp + legacy + buttons > 0)
                report.AppendLine($"  {path}: TMP={tmp} Legacy={legacy} Botones={buttons}");
        }
        if (cfg != null)
            report.AppendLine("  Variantes: " + string.Join(", ", cfg.ButtonVariants.Where(v => v != null)
                .Select(v => v.id + (v.sprite != null ? "" : " (sin sprite)"))));
        report.AppendLine("  La UI creada por código (Victoria, Derrota, mensajes) usa GameTheme en runtime.");
        Debug.Log(report.ToString());
    }

    private static int Count(string text, string token)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int count = 0, index = 0;
        while ((index = text.IndexOf(token, index, System.StringComparison.Ordinal)) >= 0) { count++; index += token.Length; }
        return count;
    }

    // ==================================================================
    // 6. Aplicación permanente (opcional)
    // ==================================================================

    /// <summary>Abre cada escena, aplica el tema con Undo y guarda solo si hubo cambios.</summary>
    public static int ApplyToScenes(UIThemeConfig cfg, IEnumerable<string> scenePaths)
    {
        if (cfg == null || scenePaths == null) return 0;
        if (cfg.ButtonLabelMaterial == null)
            Debug.LogWarning("[UI Maya] Falta el material de etiqueta (paso 4): los botones se guardarán sin contorno ni sombra.");
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return 0;

        SceneSetup[] previous = EditorSceneManager.GetSceneManagerSetup();
        int total = 0;
        try
        {
            foreach (string path in scenePaths)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Debug.LogWarning("[UI Maya] No existe " + path); continue; }

                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int changed = PrepareSceneForEditPreview(scene);   // applier en cada Canvas raíz → previsualización en Editor
                foreach (GameObject root in scene.GetRootGameObjects())
                    changed += GameTheme.ApplyToHierarchy(root, ThemeFontRole.Auto, false, false,
                        o => Undo.RecordObject(o, "Aplicar tema maya"), cfg);

                if (changed > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    total += changed;
                }
                Debug.Log($"[UI Maya] {path}: {changed} elementos actualizados.");
            }
        }
        finally
        {
            if (previous != null && previous.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
        }
        Debug.Log($"[UI Maya] Escenas: {total} elementos actualizados.");
        return total;
    }

    /// <summary>Aplica el tema a los prefabs con UI del proyecto (excepto los Btn_*_Maya y modelos 3D).</summary>
    public static int ApplyToPrefabs(UIThemeConfig cfg)
    {
        if (cfg == null) return 0;
        int total = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(PrefabsFolder + "/Btn_")) continue;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || PrefabUtility.GetPrefabAssetType(asset) == PrefabAssetType.Model) continue;
            if (asset.GetComponentsInChildren<Graphic>(true).Length == 0) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = GameTheme.ApplyToHierarchy(root, ThemeFontRole.Auto, false, false, null, cfg);
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    total += changed;
                    Debug.Log($"[UI Maya] {path}: {changed} elementos");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        Debug.Log($"[UI Maya] Prefabs: {total} elementos actualizados.");
        return total;
    }
}
