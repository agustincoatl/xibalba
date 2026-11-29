using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Controlador de las pantallas secundarias del menú (Controles, Créditos…).
///
/// - Botón REGRESAR y tecla Escape (y botón Este del mando: B / Círculo) vuelven al menú principal.
/// - Fundido a negro propio: TransitionManager.GoTo() NO sirve aquí porque necesita un
///   PlayerController en la escena y estas pantallas no tienen jugador.
/// - Igual que MenuSystem.Regresar(), destruye el TransitionManager persistente al volver al menú
///   para que una partida nueva no herede el jugador ni el checkpoint de la anterior.
/// - Usa el Input System nuevo (el proyecto tiene desactivado el Input Manager antiguo).
///
/// Colócalo en cualquier objeto de la escena y asigna el botón. Si el botón no tiene ya un OnClick
/// persistente hacia GoBack(), se conecta automáticamente al iniciar.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Xibalba/UI/Menu Sub Scene Controller")]
public class MenuSubSceneController : MonoBehaviour
{
    [Header("Destino")]
    [Tooltip("Escena a la que se regresa (debe estar en Build Settings). El menú principal es 'Menu' " +
             "(Assets/Scenes/Menu options/Menu.unity). Start.unity es el primer nivel del juego.")]
    [SerializeField] private string targetScene = "Menu";

    [Header("Botón Regresar")]
    [Tooltip("Botón que vuelve al menú.")]
    [SerializeField] private Button backButton;

    [Tooltip("Conectar el botón por código si no tiene ya un OnClick persistente hacia GoBack().")]
    [SerializeField] private bool wireButtonAtRuntime = true;

    [Tooltip("Seleccionar el botón al entrar: con teclado/mando, Enter o A lo pulsan directamente.")]
    [SerializeField] private bool selectBackButtonOnStart = false;

    [Header("Atajos")]
    [Tooltip("Volver al pulsar Escape.")]
    [SerializeField] private bool backOnEscape = true;

    [Tooltip("Volver al pulsar el botón Este del mando (B en Xbox, Círculo en PlayStation).")]
    [SerializeField] private bool backOnGamepadEast = true;

    [Header("Transición")]
    [Tooltip("Duración del fundido a negro antes de cambiar de escena (0 = sin fundido).")]
    [SerializeField, Min(0f)] private float fadeOutTime = 0.3f;

    [SerializeField] private Color fadeColor = Color.black;

    [Tooltip("Reproducir el sonido de cambio de escena del AudioManager.")]
    [SerializeField] private bool playTransitionSound = true;

    [Tooltip("Destruir el TransitionManager persistente al volver (igual que MenuSystem.Regresar).")]
    [SerializeField] private bool destroyPersistentTransitionManager = true;

    [Tooltip("Restablecer Time.timeScale a 1 al entrar (por si se llega desde una pantalla con el juego pausado).")]
    [SerializeField] private bool resetTimeScaleOnEnter = true;

    private bool leaving;
    private bool wiredAtRuntime;

    /// <summary>True mientras se está saliendo de la escena (evita dobles pulsaciones).</summary>
    public bool IsLeaving => leaving;

    // ==================================================================
    // Ciclo de vida
    // ==================================================================

    private void Awake()
    {
        if (resetTimeScaleOnEnter) Time.timeScale = 1f;

        if (backButton == null)
        {
            Debug.LogWarning("[MenuSubScene] No hay Back Button asignado en " + name +
                             ": solo funcionará la tecla Escape.", this);
            return;
        }

        if (wireButtonAtRuntime && !HasPersistentGoBack(backButton))
        {
            backButton.onClick.AddListener(GoBack);
            wiredAtRuntime = true;
        }
    }

    private void Start()
    {
        if (selectBackButtonOnStart && backButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(backButton.gameObject);
    }

    private void OnDestroy()
    {
        if (wiredAtRuntime && backButton != null) backButton.onClick.RemoveListener(GoBack);
    }

    private void Update()
    {
        if (leaving) return;
        if (BackShortcutPressed()) GoBack();
    }

    // ==================================================================
    // API pública (asignable desde el OnClick del botón)
    // ==================================================================

    /// <summary>Vuelve a la escena destino con fundido. Seguro ante pulsaciones repetidas.</summary>
    public void GoBack()
    {
        if (leaving) return;

        if (string.IsNullOrWhiteSpace(targetScene))
        {
            Debug.LogError("[MenuSubScene] Target Scene está vacío.", this);
            return;
        }

        leaving = true;
        if (backButton != null) backButton.interactable = false;
        StartCoroutine(GoBackRoutine());
    }

    // ==================================================================
    // Internos
    // ==================================================================

    private IEnumerator GoBackRoutine()
    {
        if (playTransitionSound) AudioManager.PlayCambioEscena();

        if (fadeOutTime > 0f)
        {
            Image overlay = CreateFadeOverlay();
            float t = 0f;
            while (t < fadeOutTime)
            {
                t += Time.unscaledDeltaTime;                  // funciona aunque el juego esté pausado
                if (overlay != null)
                {
                    Color c = fadeColor;
                    c.a = Mathf.Clamp01(t / fadeOutTime) * fadeColor.a;
                    overlay.color = c;
                }
                yield return null;
            }
        }

        if (destroyPersistentTransitionManager && TransitionManager.Instance != null)
            Destroy(TransitionManager.Instance.gameObject);

        if (Application.CanStreamedLevelBeLoaded(targetScene))
        {
            SceneManager.LoadScene(targetScene);
        }
        else
        {
            // Escena mal escrita o fuera de Build Settings: vuelve a la primera escena del build (el menú).
            Debug.LogError("[MenuSubScene] La escena '" + targetScene + "' no está en Build Settings. " +
                           "Se carga la escena 0.", this);
            SceneManager.LoadScene(0);
        }
    }

    private bool BackShortcutPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (backOnEscape && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) return true;

        Gamepad gamepad = Gamepad.current;
        if (backOnGamepadEast && gamepad != null && gamepad.buttonEast.wasPressedThisFrame) return true;
        return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (backOnEscape && Input.GetKeyDown(KeyCode.Escape)) return true;
        if (backOnGamepadEast && Input.GetKeyDown(KeyCode.JoystickButton1)) return true;
        return false;
#else
        return false;
#endif
    }

    /// <summary>¿El botón ya llama a GoBack() de este componente desde su OnClick del Inspector?</summary>
    private bool HasPersistentGoBack(Button button)
    {
        if (button == null) return false;
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            if (button.onClick.GetPersistentTarget(i) == this &&
                button.onClick.GetPersistentMethodName(i) == nameof(GoBack))
                return true;
        }
        return false;
    }

    /// <summary>Capa negra a pantalla completa por encima de todo (bloquea también los clics).</summary>
    private Image CreateFadeOverlay()
    {
        var go = new GameObject("FadeRegresar", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;

        var imageGO = new GameObject("Negro", typeof(RectTransform), typeof(Image));
        imageGO.transform.SetParent(go.transform, false);
        var rect = (RectTransform)imageGO.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        var image = imageGO.GetComponent<Image>();
        Color start = fadeColor;
        start.a = 0f;
        image.color = start;
        image.raycastTarget = true;
        return image;
    }
}
