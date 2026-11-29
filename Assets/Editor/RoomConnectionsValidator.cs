using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Xibalba > Salas > Validar salidas y spawns
///
/// Revisa (solo lectura) todas las escenas activas del Build Settings y comprueba que cada RoomExit
/// lleve a un SpawnPoint que exista de verdad en la escena destino. Detecta:
///   - Escena destino que no está en Build Settings.
///   - Target Spawn Id vacío o inexistente en la escena destino (el jugador aparecería en otro sitio).
///   - Ids de SpawnPoint repetidos dentro de una misma escena.
///   - SpawnPoints colocados dentro del trigger de una salida (bucle de transición al aparecer).
/// No modifica ni guarda ninguna escena.
/// </summary>
public static class RoomConnectionsValidator
{
    /// <summary>Medio tamaño aproximado del jugador (CapsuleCollider2D) alrededor del SpawnPoint.</summary>
    private static readonly Vector2 PlayerHalfSize = new Vector2(0.3f, 1.0f);
    private static readonly Vector2 PlayerCenterOffset = new Vector2(0f, 0.95f);

    private struct ExitInfo { public string Scene, Name, TargetScene, TargetSpawn; }

    [MenuItem("Xibalba/Salas/Validar salidas y spawns", priority = 0)]
    public static void ValidateMenu() => Validate(showDialog: true);

    /// <summary>Valida todas las escenas del build. Devuelve el número de problemas (-1 si no se pudo).</summary>
    public static int Validate(bool showDialog)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (showDialog) EditorUtility.DisplayDialog("Validar salas", "Sal de Play para validar las escenas.", "OK");
            return -1;
        }

        var spawnsByScene = new Dictionary<string, List<string>>();
        var exits = new List<ExitInfo>();
        var problems = new List<string>();
        var buildScenes = EditorBuildSettings.scenes.Where(s => s != null && s.enabled && System.IO.File.Exists(s.path))
                                                    .Select(s => s.path).ToList();
        var buildNames = new HashSet<string>(buildScenes.Select(System.IO.Path.GetFileNameWithoutExtension));

        try
        {
            for (int i = 0; i < buildScenes.Count; i++)
            {
                string path = buildScenes[i];
                EditorUtility.DisplayProgressBar("Validar salas", path, (float)i / buildScenes.Count);

                Scene scene = SceneManager.GetSceneByPath(path);
                bool openedHere = !scene.isLoaded;
                if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                try
                {
                    CollectScene(scene, spawnsByScene, exits, problems);
                }
                finally
                {
                    if (openedHere) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        // Cada salida debe apuntar a un spawn existente en la escena destino
        foreach (ExitInfo exit in exits)
        {
            string where = exit.Scene + " / " + exit.Name;
            if (string.IsNullOrWhiteSpace(exit.TargetScene)) { problems.Add($"{where}: Target Scene vacío."); continue; }
            if (!buildNames.Contains(exit.TargetScene)) { problems.Add($"{where}: la escena '{exit.TargetScene}' no está activa en Build Settings."); continue; }
            if (string.IsNullOrWhiteSpace(exit.TargetSpawn)) { problems.Add($"{where}: Target Spawn Id vacío (se usará un spawn por defecto)."); continue; }

            if (!spawnsByScene.TryGetValue(exit.TargetScene, out List<string> ids) ||
                !ids.Any(id => string.Equals(id?.Trim(), exit.TargetSpawn.Trim(), System.StringComparison.OrdinalIgnoreCase)))
                problems.Add($"{where}: no existe el SpawnPoint '{exit.TargetSpawn}' en '{exit.TargetScene}'. " +
                             $"Disponibles: {(ids != null && ids.Count > 0 ? string.Join(", ", ids) : "ninguno")}.");
        }

        var report = new StringBuilder($"[Salas] {buildScenes.Count} escenas, {exits.Count} salidas revisadas.\n");
        foreach (ExitInfo exit in exits.OrderBy(e => e.Scene))
            report.AppendLine($"  {exit.Scene} / {exit.Name} → {exit.TargetScene} @ '{exit.TargetSpawn}'");

        if (problems.Count == 0)
        {
            Debug.Log(report + "Todo correcto: cada salida llega a un SpawnPoint existente.");
            if (showDialog) EditorUtility.DisplayDialog("Validar salas", "Todo correcto. Detalle en la consola.", "OK");
        }
        else
        {
            Debug.LogWarning(report + "PROBLEMAS (" + problems.Count + "):\n  " + string.Join("\n  ", problems));
            if (showDialog) EditorUtility.DisplayDialog("Validar salas", problems.Count + " problema(s). Detalle en la consola.", "OK");
        }
        return problems.Count;
    }

    private static void CollectScene(Scene scene, Dictionary<string, List<string>> spawnsByScene,
                                     List<ExitInfo> exits, List<string> problems)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        SpawnPoint[] spawns = roots.SelectMany(r => r.GetComponentsInChildren<SpawnPoint>(true))
                                   .Where(s => s.gameObject.activeInHierarchy).ToArray();
        RoomExit[] roomExits = roots.SelectMany(r => r.GetComponentsInChildren<RoomExit>(true))
                                    .Where(e => e.gameObject.activeInHierarchy).ToArray();

        spawnsByScene[scene.name] = spawns.Select(s => s.id).ToList();

        // Ids repetidos
        foreach (var group in spawns.GroupBy(s => (s.id ?? "").Trim().ToLowerInvariant()).Where(g => g.Count() > 1))
            problems.Add($"{scene.name}: id de SpawnPoint repetido '{group.First().id}' en: {string.Join(", ", group.Select(s => s.name))}.");

        foreach (RoomExit exit in roomExits)
        {
            var so = new SerializedObject(exit);
            exits.Add(new ExitInfo
            {
                Scene = scene.name,
                Name = exit.name,
                TargetScene = so.FindProperty("targetScene")?.stringValue,
                TargetSpawn = so.FindProperty("targetSpawnId")?.stringValue
            });
        }

        // Spawn dentro de un trigger de salida → bucle de transición
        foreach (SpawnPoint spawn in spawns)
        {
            Vector2 center = (Vector2)spawn.transform.position + PlayerCenterOffset;
            var playerBox = new Bounds(center, PlayerHalfSize * 2f);
            foreach (RoomExit exit in roomExits)
            {
                Collider2D col = exit.GetComponent<Collider2D>();
                if (col != null && col.isTrigger && col.bounds.Intersects(playerBox))
                    problems.Add($"{scene.name}: el SpawnPoint '{spawn.id}' está dentro del trigger de '{exit.name}' " +
                                 "(el jugador saldría de la sala nada más aparecer). Sepáralo 1–2 unidades hacia el interior.");
            }
        }
    }
}
