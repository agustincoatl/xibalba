using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Aplica el tema maya (fuente, dorado, contorno y botón de piedra) a este objeto o a su rama,
/// TANTO en Play como en Modo Edición.
///
/// En Modo Edición ([ExecuteAlways] controlado):
///  - Se aplica al abrir la escena/prefab, al cambiar valores en el Inspector y al añadir hijos.
///  - Los cambios se registran con Undo (Ctrl+Z funciona) y se GUARDAN en la escena o el prefab,
///    así todo el equipo ve la piedra y la tipografía sin darle Play.
///  - Es idempotente: si el tema ya está aplicado no cambia nada, así que abrir la escena NO la
///    marca como modificada ni genera diferencias en Git.
///  - No toca prefabs en disco que no estén abiertos en Prefab Mode.
///
/// Úsalo en el Canvas raíz de cada menú (o en cada botón). Para EXCLUIR una rama del tema,
/// pon otro MayaUIApplier en ella con Style Texts y Style Buttons desactivados.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("Xibalba/UI/Maya UI Applier")]
public class MayaUIApplier : MonoBehaviour
{
    public enum ApplyScope
    {
        ThisObjectOnly,
        IncludeChildren
    }

    [Header("Config")]
    [Tooltip("Vacío = se carga automáticamente Resources/UIThemeConfig.")]
    [SerializeField] private UIThemeConfig configOverride;

    [Header("Qué se aplica")]
    [Tooltip("Fuente, color dorado y contorno en los textos.")]
    [SerializeField] private bool styleTexts = true;

    [Tooltip("Piedra 9-slice, transiciones y estilo de etiqueta en los botones.")]
    [SerializeField] private bool styleButtons = true;

    [Tooltip("Solo este objeto o también todos sus hijos.")]
    [SerializeField] private ApplyScope scope = ApplyScope.IncludeChildren;

    [Header("Botones")]
    [Tooltip("Id de la variante de piedra: gris, marron, jade, musgo, clasico. Vacío = reglas del config (nombre/texto).")]
    [SerializeField] private string buttonVariant = "";

    [Header("Textos (que no son botones)")]
    [Tooltip("Auto = por tamaño (ver UIThemeConfig). Body/Title = fuerza ese papel. Label = estilo grabado de los botones (dorado, contorno grueso y sombra).")]
    [SerializeField] private ThemeFontRole role = ThemeFontRole.Auto;

    [Tooltip("Reemplazar aunque el texto/botón use una fuente o sprite que no sea el de Unity por defecto.")]
    [SerializeField] private bool forceReplace = false;

    [Header("Cuándo")]
    [Tooltip("Aplicar cada vez que el objeto se activa en Play.")]
    [SerializeField] private bool applyOnEnable = true;

    [Tooltip("Reaplicar cuando se añaden o quitan hijos.")]
    [SerializeField] private bool reapplyWhenChildrenChange = true;

    [Tooltip("Aplicar y guardar el tema también en Modo Edición (previsualización sin Play).")]
    [SerializeField] private bool applyInEditMode = true;

    /// <summary>Config efectiva: override o la de Resources (puede ser null).</summary>
    public UIThemeConfig ActiveConfig => configOverride != null ? configOverride : GameTheme.Config;

    /// <summary>Variante de piedra; al cambiarla se reaplica.</summary>
    public string ButtonVariant
    {
        get => buttonVariant;
        set { buttonVariant = value; Refresh(); }
    }

    /// <summary>Papel tipográfico; al cambiarlo se reaplica.</summary>
    public ThemeFontRole Role
    {
        get => role;
        set { role = value; Refresh(); }
    }

    // ==================================================================
    // Ciclo de vida
    // ==================================================================

    private void OnEnable()
    {
        if (Application.isPlaying)
        {
            if (applyOnEnable) Apply();
            return;
        }
#if UNITY_EDITOR
        ScheduleEditorApply();
#endif
    }

    private void OnTransformChildrenChanged()
    {
        if (!reapplyWhenChildrenChange || scope != ApplyScope.IncludeChildren || !isActiveAndEnabled) return;
        Refresh();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // OnValidate no permite modificar otros objetos: se difiere al siguiente tick del Editor.
        if (!Application.isPlaying) ScheduleEditorApply();
    }
#endif

    /// <summary>Reaplica en el modo actual (Play: directo; Editor: diferido y con Undo).</summary>
    public void Refresh()
    {
        if (Application.isPlaying) { Apply(); return; }
#if UNITY_EDITOR
        ScheduleEditorApply();
#endif
    }

    // ==================================================================
    // Aplicación (común a Play y Editor)
    // ==================================================================

    /// <summary>Aplica el tema. Devuelve cuántos textos/botones cambiaron.</summary>
    public int Apply()
    {
        UIThemeConfig cfg = ActiveConfig;
        if (cfg == null || (!styleTexts && !styleButtons)) return 0;

        string variant = string.IsNullOrWhiteSpace(buttonVariant) ? null : buttonVariant.Trim();
        int changed = 0;

        if (scope == ApplyScope.ThisObjectOnly)
        {
            if (styleTexts && TryGetComponent(out TMP_Text tmp) && ApplyText(tmp, cfg)) changed++;
            if (styleTexts && TryGetComponent(out Text legacy) && ApplyText(legacy, cfg)) changed++;
            if (styleButtons && TryGetComponent(out Button button) &&
                GameTheme.StyleButton(button, forceReplace, null, cfg, styleTexts, variant)) changed++;
            return changed;
        }

        // Hijos: solo los elementos cuyo MayaUIApplier más cercano es ESTE.
        if (styleTexts)
        {
            foreach (TMP_Text tmp in GetComponentsInChildren<TMP_Text>(true))
                if (IsMine(tmp) && ApplyText(tmp, cfg)) changed++;
            foreach (Text legacy in GetComponentsInChildren<Text>(true))
                if (IsMine(legacy) && ApplyText(legacy, cfg)) changed++;
        }

        if (styleButtons)
        {
            foreach (Button button in GetComponentsInChildren<Button>(true))
                if (IsMine(button) && GameTheme.StyleButton(button, forceReplace, null, cfg, styleTexts, variant)) changed++;
        }

        return changed;
    }

    private bool IsMine(Component component)
    {
        return component != null && component.GetComponentInParent<MayaUIApplier>(true) == this;
    }

    private bool ApplyText(TMP_Text text, UIThemeConfig cfg)
    {
        bool isLabel = text.GetComponentInParent<Button>(true) != null;
        bool a = GameTheme.ApplyTo(text, role, forceReplace, null, cfg);
        bool b = GameTheme.ApplyTextStyle(text, isLabel, null, cfg);
        return a || b;
    }

    private bool ApplyText(Text text, UIThemeConfig cfg)
    {
        bool isLabel = text.GetComponentInParent<Button>(true) != null;
        bool a = GameTheme.ApplyTo(text, role, forceReplace, null, cfg);
        bool b = GameTheme.ApplyTextStyle(text, isLabel, null, cfg);
        return a || b;
    }

#if UNITY_EDITOR
    // ==================================================================
    // Modo Edición
    // ==================================================================

    [System.NonSerialized] private bool editorApplyQueued;

    private void ScheduleEditorApply()
    {
        if (!applyInEditMode || editorApplyQueued) return;
        editorApplyQueued = true;
        EditorApplication.delayCall += EditorApplyDeferred;
    }

    private void EditorApplyDeferred()
    {
        editorApplyQueued = false;
        if (this == null || !isActiveAndEnabled || !applyInEditMode) return;
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { ScheduleEditorApply(); return; }

        // Prefab en disco que NO está abierto en Prefab Mode: no se toca (se aplica al abrirlo).
        if (PrefabUtility.IsPartOfPrefabAsset(this)) return;

        ApplyInEditor();
    }

    /// <summary>
    /// Aplica en Modo Edición registrando Undo. Unity solo marca la escena/prefab como modificada
    /// si algún valor cambió de verdad, así que repetirlo no genera cambios.
    /// </summary>
    [ContextMenu("Aplicar tema maya ahora")]
    public int ApplyInEditor()
    {
        if (Application.isPlaying) return Apply();

        Object[] targets = CollectEditableTargets();
        if (targets.Length > 0) Undo.RecordObjects(targets, "Aplicar tema maya");

        int changed = Apply();

        foreach (Object target in targets)
        {
            if (target != null && PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
        return changed;
    }

    /// <summary>Componentes que el tema puede modificar dentro del alcance de este applier.</summary>
    private Object[] CollectEditableTargets()
    {
        var set = new HashSet<Object>();
        if (scope == ApplyScope.ThisObjectOnly)
        {
            AddIfNotNull(set, GetComponent<Graphic>());
            AddIfNotNull(set, GetComponent<Button>());
            AddIfNotNull(set, transform);
            foreach (Graphic g in GetComponentsInChildren<Graphic>(true)) { set.Add(g); set.Add(g.rectTransform); }
        }
        else
        {
            foreach (Graphic g in GetComponentsInChildren<Graphic>(true))
                if (IsMine(g)) { set.Add(g); set.Add(g.rectTransform); }
            foreach (Button b in GetComponentsInChildren<Button>(true))
                if (IsMine(b)) { set.Add(b); set.Add(b.transform); }
            foreach (Shadow s in GetComponentsInChildren<Shadow>(true))
                if (IsMine(s)) set.Add(s);
        }
        var result = new Object[set.Count];
        set.CopyTo(result);
        return result;
    }

    private static void AddIfNotNull(HashSet<Object> set, Object o)
    {
        if (o != null) set.Add(o);
    }
#endif
}
