using System;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

/// <summary>
/// Regla CENTRAL para saber si una escena es de menú (sin HUD del jugador) o jugable.
///
/// La lista vive en Assets/Resources/UIThemeConfig.asset → "Escenas de menú" (un solo lugar para todo el
/// equipo). Si el config no existe, se usa la lista por defecto: Menu, Controlls, Credits.
/// Start NO es un menú: es el primer nivel jugable (lo carga MenuSystem.Play con buildIndex + 1).
/// </summary>
public static class GameSceneRules
{
    /// <summary>Lista usada si no hay UIThemeConfig o está vacía.</summary>
    public static readonly IReadOnlyList<string> DefaultMenuScenes = new[] { "Menu", "Controlls", "Credits" };

    /// <summary>¿La escena con este nombre es de menú? (sin distinguir mayúsculas).</summary>
    public static bool IsMenuScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return false;

        UIThemeConfig cfg = GameTheme.Config;
        IReadOnlyList<string> list = cfg != null && cfg.MenuSceneNames != null && cfg.MenuSceneNames.Count > 0
            ? cfg.MenuSceneNames
            : DefaultMenuScenes;

        for (int i = 0; i < list.Count; i++)
        {
            if (!string.IsNullOrEmpty(list[i]) && string.Equals(list[i].Trim(), sceneName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>¿La escena activa es de menú?</summary>
    public static bool IsMenuScene(Scene scene) => scene.IsValid() && IsMenuScene(scene.name);

    /// <summary>¿La escena activa en este momento es de menú?</summary>
    public static bool IsInMenu => IsMenuScene(SceneManager.GetActiveScene());
}
