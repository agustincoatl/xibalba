using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Intro/cinematica breve + tutorial jugable para la escena inicial.
/// Se autoactiva en la escena "Start" (primera escena de juego).
/// Tambien puede reutilizarse como epilogo mostrando lineas finales.
/// Usa elementos ya existentes del proyecto: PlayerController, MessageManager,
/// AudioManager, TransitionManager y UI Canvas/Text en runtime.
/// </summary>
public class TutorialIntroCinematic : MonoBehaviour
{
    public static TutorialIntroCinematic Instance { get; private set; }

    [Header("Configuracion")]
    [SerializeField] private string startSceneName = "Start";
    [SerializeField] private bool playOnlyOnce = true;
    [SerializeField] private string seenPrefKey = "xibalba.tutorial.intro.seen";

    [Header("Tiempos")]
    [SerializeField] private float fadeTime = 0.6f;
    [SerializeField] private float lineDuration = 2.8f;

    private CanvasGroup overlayGroup;
    private Text titleText;
    private Text bodyText;
    private Text promptText;
    private Coroutine routine;
    private bool running;

    private struct Beat
    {
        public string title;
        public string body;
        public float hold;
        public Beat(string title, string body, float hold)
        {
            this.title = title;
            this.body = body;
            this.hold = hold;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        string configuredStartScene = Instance != null && !string.IsNullOrEmpty(Instance.startSceneName)
            ? Instance.startSceneName
            : "Start";
        if (scene.name != configuredStartScene) return;
        if (Instance != null) return;

        GameObject go = new GameObject("TutorialIntroCinematic");
        Instance = go.AddComponent<TutorialIntroCinematic>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        CreateUI();
        routine = StartCoroutine(RunIntroAndTutorial());
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }

    /// <summary>
    /// Muestra un epilogo breve reutilizando la misma cinematica.
    /// </summary>
    public static void PlayEpilogue()
    {
        if (Instance == null)
        {
            GameObject go = new GameObject("TutorialIntroCinematic");
            Instance = go.AddComponent<TutorialIntroCinematic>();
            DontDestroyOnLoad(go);
            Instance.CreateUI();
        }

        Instance.StartEpilogue();
    }

    private void StartEpilogue()
    {
        if (running) return;
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(RunEpilogue());
    }

    private IEnumerator RunIntroAndTutorial()
    {
        if (playOnlyOnce && PlayerPrefs.GetInt(seenPrefKey, 0) == 1)
        {
            Destroy(gameObject);
            yield break;
        }

        running = true;
        PlayerController player = FindPlayer();
        SetPlayerControl(player, false);

        yield return ShowSequence(new List<Beat>
        {
            new Beat("XIBALBA", "El inframundo despierta...", 2.4f),
            new Beat("EPÍLOGO / PRÓLOGO", "Antes del descenso final, el guerrero recuerda su juramento:\nrecuperar la luz robada y escapar de Xibalba.", 3.2f),
            new Beat("TU MISIÓN", "Atraviesa las salas, evita los peligros, reúne ofrendas y enfréntate a los guardianes.", 3.0f),
        });

        // Tutorial guiado (breve) sobre la escena Start.
        yield return RunTutorialSteps();

        SetPlayerControl(player, true);
        if (overlayGroup != null)
        {
            yield return Fade(overlayGroup.alpha, 0f);
            overlayGroup.gameObject.SetActive(false);
        }

        PlayerPrefs.SetInt(seenPrefKey, 1);
        PlayerPrefs.Save();
        running = false;
        Destroy(gameObject);
    }

    private IEnumerator RunEpilogue()
    {
        running = true;
        PlayerController player = FindPlayer();
        SetPlayerControl(player, false);

        yield return ShowSequence(new List<Beat>
        {
            new Beat("EPÍLOGO", "La oscuridad de Xibalba se quiebra.", 2.6f),
            new Beat("EPÍLOGO", "El guerrero emerge con la luz robada.\nEl camino termina... por ahora.", 3.2f),
        });

        SetPlayerControl(player, true);
        if (overlayGroup != null)
        {
            yield return Fade(overlayGroup.alpha, 0f);
            overlayGroup.gameObject.SetActive(false);
        }

        running = false;
    }

    private IEnumerator ShowSequence(List<Beat> beats)
    {
        CreateUI();
        overlayGroup.gameObject.SetActive(true);
        promptText.text = "Presiona ESPACIO para continuar";

        for (int i = 0; i < beats.Count; i++)
        {
            titleText.text = beats[i].title;
            bodyText.text = beats[i].body;
            yield return Fade(overlayGroup.alpha, 1f);
            float hold = beats[i].hold > 0f ? beats[i].hold : lineDuration;
            yield return WaitForAdvance(hold);
        }
    }

    private IEnumerator RunTutorialSteps()
    {
        CreateUI();
        overlayGroup.gameObject.SetActive(true);

        // Paso 1: movimiento
        yield return ShowTutorialStep("TUTORIAL: MOVIMIENTO", "Usa A / D o las flechas para moverte.", 1.0f,
            () => Mathf.Abs(GetHorizontalInput()) > 0.1f);

        // Paso 2: salto
        yield return ShowTutorialStep("TUTORIAL: SALTO", "Presiona ESPACIO para saltar.\nPuedes usar salto doble si la habilidad está activa.", 1.0f,
            () => WasJumpPressed());

        // Paso 3: dash
        yield return ShowTutorialStep("TUTORIAL: DASH", "Presiona SHIFT IZQUIERDO para hacer dash.", 0.8f,
            () => WasDashPressed());

        // Paso 4: combate
        yield return ShowTutorialStep("TUTORIAL: COMBATE", "Presiona J para atacar.\nPresiona K para lanzar el arma (si la tienes).", 0.8f,
            () => WasAttackPressed());

        // Paso 5: curación / ofrenda (informativo)
        yield return ShowTutorialStep("TUTORIAL: SUPERVIVENCIA", "H recupera vida con Ch'ulel.\nQ consume una ofrenda.\nLos checkpoints guardan tu avance.", 2.5f,
            () => WasJumpPressed() || WasAttackPressed());

        // Cierre
        titleText.text = "LISTO";
        bodyText.text = "Cruza la puerta para comenzar el descenso a Xibalba.";
        promptText.text = "Presiona ESPACIO para jugar";
        yield return Fade(overlayGroup.alpha, 1f);
        yield return WaitForAdvance(2.5f);
    }

    private IEnumerator ShowTutorialStep(string title, string body, float minTime, System.Func<bool> completed)
    {
        titleText.text = title;
        bodyText.text = body;
        promptText.text = "Realiza la acción o presiona ESPACIO para continuar";
        yield return Fade(overlayGroup.alpha, 1f);

        float t = 0f;
        while (t < minTime)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        // Espera a que el jugador complete la acción o pulse espacio para saltar.
        while (true)
        {
            if (WasContinuePressed() || (completed != null && completed()))
                break;
            yield return null;
        }

        // Pequeña confirmación visual.
        promptText.text = "¡Bien!";
        yield return WaitRealtime(0.35f);
    }

    private IEnumerator WaitForAdvance(float minHold)
    {
        float t = 0f;
        while (t < minHold)
        {
            t += Time.unscaledDeltaTime;
            if (WasContinuePressed()) yield break;
            yield return null;
        }

        // Si no pulsó, damos un pequeño margen extra; sigue pudiendo saltar.
        float extra = 1.2f;
        while (extra > 0f)
        {
            extra -= Time.unscaledDeltaTime;
            if (WasContinuePressed()) yield break;
            yield return null;
        }
    }

    private static IEnumerator WaitRealtime(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private IEnumerator Fade(float from, float to)
    {
        float t = 0f;
        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            overlayGroup.alpha = Mathf.Lerp(from, to, fadeTime <= 0f ? 1f : t / fadeTime);
            yield return null;
        }
        overlayGroup.alpha = to;
    }

    private static void SetPlayerControl(PlayerController player, bool enabled)
    {
        if (player == null) return;
        player.ControlLocked = !enabled;
        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
        if (rb != null && !enabled)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
    }

    private static PlayerController FindPlayer()
    {
        if (TransitionManager.Instance != null && TransitionManager.Instance.PlayerTransform != null)
        {
            PlayerController pc = TransitionManager.Instance.PlayerTransform.GetComponent<PlayerController>();
            if (pc != null) return pc;
        }
        return Object.FindAnyObjectByType<PlayerController>();
    }

    private static bool WasContinuePressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return false;
        return kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame;
    }

    private static bool WasJumpPressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.spaceKey.wasPressedThisFrame;
    }

    private static bool WasDashPressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.leftShiftKey.wasPressedThisFrame;
    }

    private static bool WasAttackPressed()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && (kb.jKey.wasPressedThisFrame || kb.kKey.wasPressedThisFrame);
    }

    private static float GetHorizontalInput()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return 0f;
        float x = 0f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
        return x;
    }

    private void CreateUI()
    {
        if (overlayGroup != null) return;

        GameObject canvasGO = new GameObject("TutorialCinematicCanvas");
        canvasGO.transform.SetParent(transform, false);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject panel = new GameObject("Panel");
        panel.transform.SetParent(canvasGO.transform, false);
        RectTransform panelRect = panel.AddComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        Image bg = panel.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.78f);

        overlayGroup = panel.AddComponent<CanvasGroup>();
        overlayGroup.alpha = 0f;
        overlayGroup.interactable = false;
        overlayGroup.blocksRaycasts = false;

        titleText = CreateText(panel.transform, "Title", new Vector2(0.5f, 0.68f), new Vector2(1400f, 120f), 62, FontStyle.Bold, new Color(0.95f, 0.82f, 0.35f));
        bodyText = CreateText(panel.transform, "Body", new Vector2(0.5f, 0.45f), new Vector2(1400f, 260f), 36, FontStyle.Normal, Color.white);
        promptText = CreateText(panel.transform, "Prompt", new Vector2(0.5f, 0.16f), new Vector2(1200f, 80f), 24, FontStyle.Italic, new Color(0.9f, 0.9f, 0.9f, 0.9f));

        panel.SetActive(false);
    }

    private static Text CreateText(Transform parent, string name, Vector2 anchor, Vector2 size, int fontSize, FontStyle style, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rect = go.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;

        Text text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = "";
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        return text;
    }
}


