using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Oculta un HUD del jugador en las escenas de menú y lo vuelve a mostrar en las jugables.
///
/// Pensado para HUDs persistentes (DontDestroyOnLoad) como la barra Ch'ulel (HealingHUD):
///  - Escucha SceneManager.sceneLoaded y activeSceneChanged.
///  - NO desactiva el GameObject raíz (así sigue escuchando los cambios de escena y su Update
///    sigue funcionando): solo apaga los Canvas / CanvasGroup / contenedores visuales asignados.
///  - Se evalúa también en Awake y en Start, así que si el juego arranca en el menú el HUD nunca
///    llega a dibujarse.
///
/// Qué escenas son "menú" lo decide GameSceneRules (lista en Resources/UIThemeConfig.asset).
///
/// Uso en el Inspector: añádelo al objeto raíz del HUD. Si dejas las listas vacías, oculta
/// automáticamente todos los Canvas de ese objeto y sus hijos. Para HUDs creados por código basta con
/// go.AddComponent&lt;HUDVisibilityByScene&gt;().
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Xibalba/UI/HUD Visibility By Scene")]
public class HUDVisibilityByScene : MonoBehaviour
{
    [Header("Qué se oculta (vacío = todos los Canvas de este objeto y sus hijos)")]
    [Tooltip("Canvas que se desactivan (enabled = false). Deja de dibujarse sin desactivar el objeto.")]
    [SerializeField] private Canvas[] canvases = new Canvas[0];

    [Tooltip("CanvasGroups que se ponen a alpha 0 y dejan de recibir clics.")]
    [SerializeField] private CanvasGroup[] canvasGroups = new CanvasGroup[0];

    [Tooltip("Contenedores visuales que se desactivan (SetActive). NUNCA pongas aquí este mismo objeto.")]
    [SerializeField] private GameObject[] visualRoots = new GameObject[0];

    [Tooltip("Si las tres listas están vacías, buscar los Canvas de este objeto y sus hijos.")]
    [SerializeField] private bool autoFindCanvases = true;

    [Header("Reglas")]
    [Tooltip("Ocultar en las escenas de menú (lista en UIThemeConfig → Escenas de menú).")]
    [SerializeField] private bool hideInMenuScenes = true;

    [Tooltip("Ocultar también cuando no hay ningún jugador activo en la escena (pantallas de carga, cinemáticas…).")]
    [SerializeField] private bool hideWhenNoActivePlayer = true;

    [Tooltip("Mostrar mensajes en consola cada vez que cambia la visibilidad.")]
    [SerializeField] private bool debugLog = false;

    private bool? currentVisible;
    private Coroutine delayedRefresh;

    /// <summary>¿El HUD se está mostrando ahora?</summary>
    public bool IsVisible => currentVisible ?? true;

    // ==================================================================
    // Ciclo de vida
    // ==================================================================

    private void Awake()
    {
        CollectTargetsIfEmpty();
        Refresh();                                   // si se arranca en el menú, se oculta antes del primer frame
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
        Refresh();
    }

    private void Start()
    {
        Refresh();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        if (delayedRefresh != null) { StopCoroutine(delayedRefresh); delayedRefresh = null; }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RefreshNowAndNextFrame();
    private void OnActiveSceneChanged(Scene previous, Scene next) => RefreshNowAndNextFrame();

    // ==================================================================
    // API
    // ==================================================================

    /// <summary>Recalcula si el HUD debe verse en la escena activa y lo aplica.</summary>
    public void Refresh()
    {
        SetVisible(ShouldBeVisible());
    }

    /// <summary>Añade un Canvas a ocultar (útil para HUDs que crean su Canvas por código).</summary>
    public void RegisterCanvas(Canvas canvas)
    {
        if (canvas == null) return;
        foreach (Canvas c in canvases) if (c == canvas) return;
        System.Array.Resize(ref canvases, canvases.Length + 1);
        canvases[canvases.Length - 1] = canvas;
        currentVisible = null;                        // forzar reaplicar
        Refresh();
    }

    // ==================================================================
    // Internos
    // ==================================================================

    private bool ShouldBeVisible()
    {
        Scene active = SceneManager.GetActiveScene();
        if (hideInMenuScenes && GameSceneRules.IsMenuScene(active)) return false;
        if (hideWhenNoActivePlayer && !HasActivePlayer()) return false;
        return true;
    }

    /// <summary>
    /// ¿Hay un jugador activo? Se comprueba el GameObject (no el componente) porque TransitionManager
    /// desactiva PlayerController durante los cambios de sala y el HUD no debe parpadear.
    /// </summary>
    private static bool HasActivePlayer()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>(FindObjectsInactive.Exclude);
        return player != null && player.gameObject.activeInHierarchy;
    }

    /// <summary>Tras cargar una escena el jugador puede aparecer en los Start: se reevalúa también el frame siguiente.</summary>
    private void RefreshNowAndNextFrame()
    {
        Refresh();
        if (!isActiveAndEnabled) return;
        if (delayedRefresh != null) StopCoroutine(delayedRefresh);
        delayedRefresh = StartCoroutine(RefreshNextFrame());
    }

    private IEnumerator RefreshNextFrame()
    {
        yield return null;
        delayedRefresh = null;
        Refresh();
    }

    private void CollectTargetsIfEmpty()
    {
        bool empty = (canvases == null || canvases.Length == 0) &&
                     (canvasGroups == null || canvasGroups.Length == 0) &&
                     (visualRoots == null || visualRoots.Length == 0);
        if (!autoFindCanvases || !empty) return;

        canvases = GetComponentsInChildren<Canvas>(true);
    }

    private void SetVisible(bool visible)
    {
        if (currentVisible.HasValue && currentVisible.Value == visible) return;
        currentVisible = visible;

        if (canvases != null)
            foreach (Canvas canvas in canvases)
                if (canvas != null) canvas.enabled = visible;

        if (canvasGroups != null)
            foreach (CanvasGroup group in canvasGroups)
            {
                if (group == null) continue;
                group.alpha = visible ? 1f : 0f;
                group.blocksRaycasts = visible;
                group.interactable = visible;
            }

        if (visualRoots != null)
            foreach (GameObject root in visualRoots)
            {
                if (root == null) continue;
                if (root == gameObject)
                {
                    Debug.LogWarning("[HUDVisibility] " + name + " está en Visual Roots: se ignora para no dejar de " +
                                     "escuchar los cambios de escena. Usa Canvases o un hijo.", this);
                    continue;
                }
                root.SetActive(visible);
            }

        if (debugLog)
            Debug.Log("[HUDVisibility] " + name + (visible ? " visible" : " oculto") + " en " +
                      SceneManager.GetActiveScene().name, this);
    }
}
