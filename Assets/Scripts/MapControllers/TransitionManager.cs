using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class TransitionManager : MonoBehaviour
{
    public static TransitionManager Instance { get; private set; }

    [SerializeField] private PlayerController player;
    [SerializeField] private CanvasGroup fadeGroup;
    [SerializeField] private float fadeTime = 0.3f;

    // Último checkpoint (para respawn cuando mueres)
    private string checkpointScene;
    private string checkpointSpawn;

    private bool busy;
    public Transform PlayerTransform => player != null ? player.transform : null;

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; } // evita duplicados al volver a una sala
        Instance = this;
        DontDestroyOnLoad(gameObject);                        // debe ser un objeto raíz de la jerarquía

        SceneManager.sceneLoaded += OnSceneLoaded;
        checkpointScene = SceneManager.GetActiveScene().name;
        checkpointSpawn = "Inicio";
        RebindPlayer();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RebindPlayer();
    }

    private void RebindPlayer()
    {
        if (player == null)
            player = FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
    }

    public void GoTo(string sceneName, string spawnId)
    {
        if (busy) return;
        AudioManager.PlayCambioEscena();
        StartCoroutine(TransitionRoutine(sceneName, spawnId, false));
    }

    public void SetCheckpoint(string spawnId)
    {
        checkpointScene = SceneManager.GetActiveScene().name;
        checkpointSpawn = spawnId;
    }

    public void Respawn()
    {
        if (busy) return;
        RebindPlayer();
        StartCoroutine(TransitionRoutine(checkpointScene, checkpointSpawn, true));
    }

    // Reutiliza el fade de cambio de sala para un teleport dentro de la misma
    // escena (tile de dano que devuelve al jugador a su punto seguro).
    public IEnumerator FadeTeleport(PlayerController target, Vector3 destination)
    {
        if (target == null) yield break;

        if (busy || fadeGroup == null)
        {
            target.TeleportTo(destination);
            yield break;
        }

        busy = true;
        Rigidbody2D rb = target.GetComponent<Rigidbody2D>();
        bool previousLock = target.ControlLocked;
        bool previousSimulated = rb != null && rb.simulated;

        target.ControlLocked = true;
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = false;
        }

        yield return Fade(1f);

        target.TeleportTo(destination);
        Physics2D.SyncTransforms();
        target.ResetSafePosition();

        yield return null;

        if (rb != null) rb.simulated = previousSimulated;
        yield return Fade(0f);

        target.ControlLocked = previousLock;
        busy = false;
    }

    private IEnumerator TransitionRoutine(string sceneName, string spawnId, bool restoreHealth)
    {
        busy = true;
        RebindPlayer();
        if (player == null)
        {
            busy = false;
            yield break;
        }
        var rb = player.GetComponent<Rigidbody2D>();

        player.enabled = false;               // sin control durante la transición
        rb.linearVelocity = Vector2.zero;
        rb.simulated = false;

        yield return Fade(1f);

        yield return SceneManager.LoadSceneAsync(sceneName);
        RebindPlayer();
        if (player == null)
        {
            busy = false;
            yield break;
        }

        bool hasWorldCheckpoint = restoreHealth &&
            GameManager.Instance != null &&
            GameManager.Instance.HasCheckpoint &&
            GameManager.Instance.CheckpointScene == sceneName;

        if (hasWorldCheckpoint)
        {
            // El checkpoint fisico es la autoridad para un retry. No usar el
            // spawn "Inicio", que puede pertenecer a otra sala o escena.
            player.transform.position = GameManager.Instance.CheckpointPosition;
        }
        else
        {
            // Prioridad estricta: id exacto de la puerta > id = nombre de escena > primero (aviso).
            // Antes se aceptaba "id exacto O nombre de escena" en el mismo bucle y ganaba el primero
            // que devolvia FindObjectsByType (orden NO garantizado): al volver de Room-03 a Room-00
            // podia elegirse el spawn "Room-00" (arriba) en vez de "Room-003" (abajo, junto a la puerta).
            SpawnPoint chosen = FindSpawnPoint(spawnId, sceneName);

            if (chosen != null)
            {
                Rigidbody2D body = player.GetComponent<Rigidbody2D>();
                if (body != null) body.position = chosen.transform.position;
                player.transform.position = chosen.transform.position;
            }
        }

        Physics2D.SyncTransforms();
        player.ResetSafePosition();

        if (restoreHealth) player.Revive(player.maxHealth, true);

        yield return null;                    // deja que la cámara se acomode
        rb.simulated = true;
        player.enabled = true;

        yield return Fade(0f);
        busy = false;
    }

    /// <summary>
    /// Busca el SpawnPoint de destino en la escena recien cargada:
    ///  1) el que tiene exactamente el id pedido por la salida (targetSpawnId),
    ///  2) si no existe, el que se llama como la escena (compatibilidad con salidas antiguas),
    ///  3) si tampoco, el primero por orden alfabetico (determinista) y se avisa en consola.
    /// </summary>
    private static SpawnPoint FindSpawnPoint(string spawnId, string sceneName)
    {
        SpawnPoint[] points = FindObjectsByType<SpawnPoint>(FindObjectsInactive.Exclude);
        if (points == null || points.Length == 0)
        {
            Debug.LogWarning("[TransitionManager] La escena '" + sceneName + "' no tiene ningun SpawnPoint activo.");
            return null;
        }

        SpawnPoint byScene = null;
        SpawnPoint firstByName = null;
        foreach (SpawnPoint sp in points)
        {
            if (sp == null) continue;
            if (SameId(sp.id, spawnId)) return sp;                              // 1) coincidencia exacta: gana siempre
            if (byScene == null && SameId(sp.id, sceneName)) byScene = sp;
            if (firstByName == null || string.CompareOrdinal(sp.name, firstByName.name) < 0) firstByName = sp;
        }

        if (byScene != null)
        {
            if (!string.IsNullOrWhiteSpace(spawnId) && !SameId(spawnId, sceneName))
                Debug.LogWarning("[TransitionManager] No existe el SpawnPoint '" + spawnId + "' en '" + sceneName +
                                 "'. Se usa el spawn '" + byScene.id + "'. Revisa el Target Spawn Id de la salida.");
            return byScene;
        }

        Debug.LogWarning("[TransitionManager] No existe el SpawnPoint '" + spawnId + "' en '" + sceneName +
                         "'. Se usa '" + firstByName.id + "' (" + firstByName.name + ").");
        return firstByName;
    }

    private static bool SameId(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        return string.Equals(a.Trim(), b.Trim(), System.StringComparison.OrdinalIgnoreCase);
    }

    private IEnumerator Fade(float target)
    {
        float start = fadeGroup.alpha;
        float t = 0f;
        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            fadeGroup.alpha = Mathf.Lerp(start, target, t / fadeTime);
            yield return null;
        }
        fadeGroup.alpha = target;
    }

    public void ResetSafePosition()
    {
        if (player != null) player.ResetSafePosition();
    }
}
