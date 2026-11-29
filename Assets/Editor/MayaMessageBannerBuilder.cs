using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Xibalba > UI Maya > Crear banner de mensajes (BannerMensajeMaya)
///
/// 1. Importa los sprites del banner (Point, sin compresión) con los bordes 9-slice del UIThemeConfig.
/// 2. Crea/actualiza Assets/Art/Prefabs/UI/BannerMensajeMaya.prefab (el GUID se conserva).
/// 3. Lo registra en Assets/Resources/UIThemeConfig.asset → MessageManager lo usa automáticamente.
///
/// No toca ninguna escena: todos los MessageManager.Show(...) del juego pasan a verse como cartucho maya.
/// </summary>
public static class MayaMessageBannerBuilder
{
    public const string BannerSpritePath = "Assets/Art/UI/Banners/banner_maya.png";
    public const string OrnamentSpritePath = "Assets/Art/UI/Banners/ornamento_jade.png";
    public const string PrefabPath = "Assets/Art/Prefabs/UI/BannerMensajeMaya.prefab";

    [MenuItem("Xibalba/UI Maya/Crear banner de mensajes (BannerMensajeMaya)", priority = 60)]
    public static void BuildMenu()
    {
        GameObject prefab = Build(out string report);
        if (prefab != null) Debug.Log("[UI Maya] " + report);
        else EditorUtility.DisplayDialog("Banner de mensajes", report, "OK");
    }

    [MenuItem("Xibalba/UI Maya/Probar mensaje (en Play)", priority = 61)]
    private static void TestMessage()
    {
        if (!Application.isPlaying) { EditorUtility.DisplayDialog("Probar mensaje", "Entra en Play y vuelve a usar este menú.", "OK"); return; }
        MessageManager.Show("Checkpoint guardado");
        MessageManager.Show("La puerta está sellada. Necesitas una Llave de Jade para abrirla.", 3f);
    }

    /// <summary>Configura sprites, crea el prefab y lo asigna al config. Devuelve el prefab o null.</summary>
    public static GameObject Build(out string report)
    {
        UIThemeConfig cfg = ApplyMayaUITheme.LoadOrCreateConfig(false);
        if (cfg == null) { report = "Falta " + ApplyMayaUITheme.ConfigAssetPath + " (Xibalba > UI Maya > Configurar assets)."; return null; }

        Sprite banner = ConfigureSprite(BannerSpritePath, cfg.BannerSpriteBorder);
        Sprite ornament = ConfigureSprite(OrnamentSpritePath, Vector4.zero);
        if (banner == null) { report = "No se encontró " + BannerSpritePath; return null; }

        SetConfig(cfg, "bannerSprite", banner);
        if (ornament != null) SetConfig(cfg, "bannerOrnament", ornament);

        GameObject prefab = CreatePrefab(cfg);
        if (prefab == null) { report = "No se pudo guardar " + PrefabPath; return null; }

        SetConfig(cfg, "messageBannerPrefab", prefab);
        AssetDatabase.SaveAssets();
        report = "Banner listo: " + PrefabPath + " (asignado en UIThemeConfig → Mensajes in-game).";
        return prefab;
    }

    // ------------------------------------------------------------------

    /// <summary>Sprite (2D and UI), Point, sin compresión ni mipmaps, con bordes 9-slice (izq, abajo, der, arriba).</summary>
    private static Sprite ConfigureSprite(string path, Vector4 border)
    {
        if (!File.Exists(path)) return null;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return null;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.spriteBorder = border;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void SetConfig(UIThemeConfig cfg, string field, Object value)
    {
        var so = new SerializedObject(cfg);
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null) { Debug.LogError("[UI Maya] UIThemeConfig no tiene el campo " + field); return; }
        prop.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(cfg);
    }

    /// <summary>
    /// BannerMensajeMaya [Image 9-slice · CanvasGroup · HorizontalLayoutGroup · ContentSizeFitter · MayaMessageBanner]
    ///   ├─ OrnamentoIzq [Image · LayoutElement]
    ///   ├─ Texto        [TextMeshProUGUI · LayoutElement]
    ///   └─ OrnamentoDer [Image · LayoutElement]
    /// </summary>
    private static GameObject CreatePrefab(UIThemeConfig cfg)
    {
        string folder = Path.GetDirectoryName(PrefabPath)?.Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Art/Prefabs", "UI");

        var root = new GameObject("BannerMensajeMaya", typeof(RectTransform), typeof(Image), typeof(CanvasGroup),
            typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(MayaMessageBanner));
        try
        {
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);   // abajo al centro
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = cfg.BannerPosition;

            var group = root.GetComponent<CanvasGroup>();
            group.alpha = 1f;                       // visible en el prefab para poder editarlo; en Play arranca oculto
            group.interactable = false;
            group.blocksRaycasts = false;

            var layout = root.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = root.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Image left = CreateOrnament(root.transform, "OrnamentoIzq");

            var textGO = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            textGO.transform.SetParent(root.transform, false);
            var text = textGO.GetComponent<TextMeshProUGUI>();
            text.text = "Checkpoint guardado";
            var textLayout = textGO.GetComponent<LayoutElement>();
            textLayout.flexibleWidth = 0f;

            Image right = CreateOrnament(root.transform, "OrnamentoDer");

            var banner = root.GetComponent<MayaMessageBanner>();
            var so = new SerializedObject(banner);
            so.FindProperty("canvasGroup").objectReferenceValue = group;
            so.FindProperty("background").objectReferenceValue = root.GetComponent<Image>();
            so.FindProperty("messageText").objectReferenceValue = text;
            so.FindProperty("textLayout").objectReferenceValue = textLayout;
            so.FindProperty("layoutGroup").objectReferenceValue = layout;
            so.FindProperty("leftOrnament").objectReferenceValue = left;
            so.FindProperty("rightOrnament").objectReferenceValue = right;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Estilo del tema horneado en el prefab (para verlo igual en el Editor) + ancho ajustado al texto de ejemplo
            banner.ApplyTheme(cfg);
            textLayout.preferredWidth = Mathf.Clamp(text.GetPreferredValues(text.text, cfg.BannerMaxTextWidth, 0f).x, 120f, cfg.BannerMaxTextWidth);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            return ok ? prefab : null;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Image CreateOrnament(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.flexibleWidth = 0f;
        le.flexibleHeight = 0f;
        return go.GetComponent<Image>();
    }
}
