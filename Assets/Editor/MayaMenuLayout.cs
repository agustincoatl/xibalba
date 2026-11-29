using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Xibalba > UI Maya > Distribuir menú principal (dos columnas inferiores)
///
/// Composición del fondo (Assets/Art/Photos/Menu.jpeg, 16:9):
///   - Jefe izquierdo sobre pilar (≈ x 8–33 %), enemigo sobre el pilar central (≈ x 43–62 %, arriba),
///     jefe derecho sobre pilar (≈ x 67–92 %), pirámide y eclipse arriba al centro.
///   - Guerrero en primer plano: ≈ x 24–72 % (con la espada), del 38 % de alto hacia abajo.
///   - Zonas libres: esquinas inferiores (rocas y follaje), por debajo de los braseros.
///
/// Distribución (Canvas de referencia 1920×1080):
///   Botones_Izquierda  (ancla abajo-izquierda)  → JUGAR, CONTROLES
///   Botones_Derecha    (ancla abajo-derecha)    → CRÉDITOS, SALIR
///   Todos los botones: 360×72, separación 18, margen 56 (lateral) y 48 (inferior).
///
/// Los botones NO se recrean: solo se re-parentan, así OnClick, MenuSystem, TransitionManager
/// y cualquier otra referencia siguen intactas. Todo con Undo (Ctrl+Z).
/// </summary>
public static class MayaMenuLayout
{
    // ------------------------------------------------------------------
    // Valores de diseño (Canvas de referencia 1920×1080)
    public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
    public static readonly Vector2 ButtonSize = new Vector2(360f, 72f);
    public const float Spacing = 18f;
    public const float SideMargin = 56f;
    public const float BottomMargin = 48f;

    private const string LeftGroupName = "Botones_Izquierda";
    private const string RightGroupName = "Botones_Derecha";

    /// <summary>Palabras clave (sin acentos) → columna y orden (0 = arriba).</summary>
    private static readonly (string keywords, bool left, int order)[] Slots =
    {
        ("jugar|play|start|iniciar", true, 0),
        ("control|opcion|option", true, 1),
        ("credit", false, 0),
        ("salir|exit|quit", false, 1),
    };

    [MenuItem("Xibalba/UI Maya/Distribuir menú principal (dos columnas inferiores)", priority = 40)]
    public static void ApplyToActiveScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!Apply(scene, out string report))
        {
            EditorUtility.DisplayDialog("Distribuir menú", report, "OK");
            return;
        }
        Debug.Log("[UI Maya] " + report + "\nRevisa la escena y guárdala (Ctrl+S).");
    }

    /// <summary>Aplica la distribución a los 4 botones del menú de la escena. Devuelve false si no los encuentra.</summary>
    public static bool Apply(Scene scene, out string report)
    {
        report = "";
        if (!scene.IsValid() || !scene.isLoaded) { report = "No hay una escena abierta."; return false; }

        // --- 1. Localizar los botones por nombre o texto
        var found = new Dictionary<int, Button>();
        foreach (Button button in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Button>(true)))
        {
            string text = UIThemeConfig.Normalize(button.name + " " + LabelText(button));
            for (int i = 0; i < Slots.Length; i++)
            {
                if (found.ContainsKey(i)) continue;
                if (Slots[i].keywords.Split('|').Any(k => text.Contains(k))) { found[i] = button; break; }
            }
        }
        if (found.Count == 0) { report = "No se encontraron botones Jugar/Controles/Créditos/Salir en " + scene.path; return false; }

        // --- 2. Padre común (p. ej. la imagen de fondo "Menu") y Canvas
        Transform parent = ContainerParent(found.Values.First().transform);
        if (found.Values.Any(b => ContainerParent(b.transform) != parent))
            parent = found.Values.First().GetComponentInParent<Canvas>(true).transform;

        Undo.SetCurrentGroupName("Distribuir menú maya");
        int undoGroup = Undo.GetCurrentGroup();

        // --- 3. Canvas Scaler: escala con la pantalla (antes era Constant Pixel Size)
        Canvas canvas = parent.GetComponentInParent<Canvas>(true);
        if (canvas != null) canvas = canvas.rootCanvas;
        CanvasScaler scaler = canvas != null ? canvas.GetComponent<CanvasScaler>() : null;
        if (scaler != null)
        {
            Undo.RecordObject(scaler, "Canvas Scaler");
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        // --- 4. Contenedores con VerticalLayoutGroup
        RectTransform left = GetOrCreateGroup(parent, LeftGroupName, true);
        RectTransform right = GetOrCreateGroup(parent, RightGroupName, false);

        // --- 5. Re-parentar y uniformar los botones
        foreach (KeyValuePair<int, Button> pair in found.OrderBy(p => Slots[p.Key].order))
        {
            var slot = Slots[pair.Key];
            Button button = pair.Value;
            var rect = (RectTransform)button.transform;

            Undo.SetTransformParent(rect, slot.left ? left : right, "Mover botón");
            Undo.RecordObject(rect, "Botón uniforme");
            rect.SetSiblingIndex(Mathf.Min(slot.order, rect.parent.childCount - 1));
            rect.localScale = Vector3.one;                        // fuera escalas sueltas (×1.86…×2.04)
            rect.localRotation = Quaternion.identity;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = ButtonSize;

            LayoutElement element = button.GetComponent<LayoutElement>();
            if (element == null) element = Undo.AddComponent<LayoutElement>(button.gameObject);
            Undo.RecordObject(element, "Tamaño uniforme");
            element.ignoreLayout = false;
            element.minWidth = element.preferredWidth = ButtonSize.x;
            element.minHeight = element.preferredHeight = ButtonSize.y;
            element.flexibleWidth = element.flexibleHeight = 0f;
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(left);
        LayoutRebuilder.ForceRebuildLayoutImmediate(right);

        // --- 6. Tema en Modo Edición (applier en el Canvas) y mismo tamaño de letra en los 4 botones.
        //     Primero se libera el tamaño de letra (algunas etiquetas venían fijas a 24) para que el tema
        //     lo calcule según la altura del botón; luego se iguala al menor que quepa en los cuatro.
        foreach (Button button in found.Values)
        {
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            if (label == null) continue;
            Undo.RecordObject(label, "Liberar tamaño de letra");
            label.enableAutoSizing = true;
            label.fontSizeMax = 200f;      // el tema lo limita a (alto interior × Label Size To Height)
            label.fontSize = 200f;
        }
        ApplyMayaUITheme.PrepareSceneForEditPreview(scene);
        UnifyLabelSizes(found.Values);
        if (canvas != null && canvas.GetComponent<MayaUIApplier>() is MayaUIApplier applier) applier.ApplyInEditor();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);

        report = $"Menú distribuido en {scene.path}: " + string.Join(", ",
            found.OrderBy(p => p.Key).Select(p => $"{p.Value.name} → {(Slots[p.Key].left ? "izquierda" : "derecha")} #{Slots[p.Key].order + 1}"));
        return true;
    }

    /// <summary>Crea o reutiliza un contenedor anclado a la esquina inferior izquierda o derecha.</summary>
    private static RectTransform GetOrCreateGroup(Transform parent, string name, bool left)
    {
        Transform existing = parent.Find(name);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Crear " + name);
            Undo.SetTransformParent(go.transform, parent, "Crear " + name);
            go.layer = parent.gameObject.layer;
        }

        var rect = (RectTransform)go.transform;
        Undo.RecordObject(rect, "Layout " + name);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        rect.anchorMin = rect.anchorMax = new Vector2(left ? 0f : 1f, 0f);    // esquina inferior
        rect.pivot = new Vector2(left ? 0f : 1f, 0f);
        rect.anchoredPosition = new Vector2(left ? SideMargin : -SideMargin, BottomMargin);
        rect.sizeDelta = new Vector2(ButtonSize.x, ButtonSize.y * 2f + Spacing);

        VerticalLayoutGroup group = go.GetComponent<VerticalLayoutGroup>();
        if (group == null) group = Undo.AddComponent<VerticalLayoutGroup>(go);
        Undo.RecordObject(group, "Layout " + name);
        group.padding = new RectOffset(0, 0, 0, 0);
        group.spacing = Spacing;
        group.childAlignment = left ? TextAnchor.LowerLeft : TextAnchor.LowerRight;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = false;
        group.childForceExpandHeight = false;
        group.childScaleWidth = false;
        group.childScaleHeight = false;
        group.reverseArrangement = false;
        return rect;
    }

    /// <summary>
    /// Iguala el tamaño de letra: todos usan el menor de los tamaños que caben (así "JUGAR" no se ve
    /// más grande que "CONTROLES"). El tema conserva este máximo en sucesivas aplicaciones.
    /// </summary>
    private static void UnifyLabelSizes(IEnumerable<Button> buttons)
    {
        List<TMP_Text> labels = buttons.Select(b => b.GetComponentInChildren<TMP_Text>(true)).Where(l => l != null).ToList();
        if (labels.Count == 0) return;

        foreach (TMP_Text label in labels) label.ForceMeshUpdate(true, true);
        float size = Mathf.Floor(labels.Min(l => l.fontSize));   // tamaño ya resuelto por Auto Size

        foreach (TMP_Text label in labels)
        {
            Undo.RecordObject(label, "Tamaño de letra uniforme");
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = Mathf.Min(12f, size);
            label.fontSize = size;
        }
    }

    /// <summary>Padre "real" del botón: si ya está en un contenedor de esta herramienta, el padre del contenedor.</summary>
    private static Transform ContainerParent(Transform button)
    {
        Transform p = button.parent;
        if (p != null && (p.name == LeftGroupName || p.name == RightGroupName)) p = p.parent;
        return p;
    }

    private static string LabelText(Button button)
    {
        TMP_Text tmp = button.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) return tmp.text;
        Text legacy = button.GetComponentInChildren<Text>(true);
        return legacy != null ? legacy.text : "";
    }
}
