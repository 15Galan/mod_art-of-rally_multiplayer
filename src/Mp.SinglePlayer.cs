using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Pantalla «un jugador»: los modos del juego salen del menú principal, que así distingue entre
    /// un jugador y multijugador. Se mueven los botones originales (no copias), así que cada modo
    /// se abre exactamente igual que antes.
    /// </summary>
    public sealed partial class Mp
    {
        /// <summary>Botones de los modos del juego, en el orden del menú principal.</summary>
        static readonly string[] SinglePlayerModes =
        {
            "Career (Button)", "Time Attack (Button)", "Custom Rally (Button)", "Online Events (Button)", "Free Roam (Button)",
        };

        Ui.KitScreen singleScreen;
        CustomButton singleButton;
        readonly List<Selectable> singleModes = new List<Selectable>();
        /// <summary>Pantallas que abren los botones que siguen en el menú principal (ajustes, mods…).</summary>
        readonly HashSet<Panel> mainMenuTargets = new HashSet<Panel>();

        void ResetSinglePlayerRefs()
        {
            singleScreen = null;
            singleButton = null;
            singleModes.Clear();
            mainMenuTargets.Clear();
        }

        /// <summary>
        /// Mueve los modos del juego a la pantalla «un jugador» y pone en su sitio el botón que la
        /// abre. Devuelve ese botón, o null si el menú no es el esperado (entonces no se toca nada).
        /// </summary>
        Selectable BuildSinglePlayer()
        {
            var main = panels.MainPanel;
            var found = new List<Selectable>();
            foreach (var name in SinglePlayerModes)
            {
                Selectable mode = null;
                foreach (var b in main.GetComponentsInChildren<Button>(true))
                    if (b.name == name) { mode = b; break; }
                if (!mode || (found.Count > 0 && mode.transform.parent != found[0].transform.parent))
                {
                    Plugin.Log.LogWarning($"'{name}' not found in the main menu column: the 'un jugador' screen is not created.");
                    return null;
                }
                found.Add(mode);
            }
            var column = found[0].transform.parent;

            singleScreen = Ui.KitScreen.Create("Single Player", "un jugador");
            var mainLayout = column.GetComponent<VerticalLayoutGroup>();
            if (mainLayout) Ui.KitScreen.Stack(singleScreen.Column.gameObject, mainLayout.spacing);

            singleButton = CloneMenuButton(found[0], column, found[0].transform.GetSiblingIndex(),
                "Single Player (Button)", "un jugador", OpenSinglePlayer);
            foreach (var mode in found) mode.transform.SetParent(singleScreen.Column, false);
            singleModes.AddRange(found);
            LayoutRebuilder.ForceRebuildLayoutImmediate(singleScreen.Column);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)column);

            Ui.KitScreen.LinkVertical(singleModes, wrap: true);
            // Al abrirla se rehace por si algún modo ha dejado de estar disponible.
            singleScreen.Pushed = () => Ui.KitScreen.LinkVertical(singleModes, wrap: true);
            // El menú principal seleccionaba siempre su primer botón al abrirse («carrera»). Ahora
            // empieza en «un jugador» y, al volver, recuerda el último botón usado (p. ej. «multijugador»).
            main.FirstSelected = singleButton.gameObject;
            main.AlwaysResetLastSelected = false;
            CollectMainMenuTargets(column);
            Plugin.Log.LogInfo("Single player modes moved to the 'un jugador' screen.");
            return singleButton;
        }

        void OpenSinglePlayer()
        {
            if (singleScreen) singleScreen.Push(singleModes[0].gameObject);
        }

        /// <summary>
        /// Al volver de un tramo (o tras la animación de fin de temporada) el juego apila el menú
        /// principal y, encima, la pantalla del modo. Se mete «un jugador» entre las dos para que
        /// «atrás» pase por ella, como si se hubiera llegado desde el menú.
        /// </summary>
        void TickSinglePlayerStack()
        {
            if (!singleScreen || reopenRoom || InRoom || LocalPhase != Phase.Menu) return;
            var stack = Traverse.Create(panels).Field("panelStack").GetValue<Stack<Panel>>();
            if (stack == null || stack.Count < 2) return;
            var topFirst = stack.ToArray();
            int n = topFirst.Length;
            var above = topFirst[n - 2];
            if (topFirst[n - 1] != panels.MainPanel || !IsSinglePlayerPanel(above)) return;

            stack.Clear();
            stack.Push(panels.MainPanel);
            stack.Push(singleScreen.Panel);
            for (int i = n - 2; i >= 0; i--) stack.Push(topFirst[i]);
            // Al volver, seleccionado el modo del que se viene.
            var mode = ModeButton(GameModeManager.GameMode);
            singleScreen.Panel.FirstSelected = (mode ? mode : singleModes[0]).gameObject;
            Traverse.Create(singleScreen.Panel).Field("LastSelected").SetValue(null);
            Plugin.Log.LogInfo($"'un jugador' screen inserted under '{above.name}'.");
        }

        /// <summary>
        /// Al volver de un tramo, el juego abre el menú principal antes de que el mod lo reorganice y
        /// selecciona «carrera», que acaba en la pantalla «un jugador» (oculta): sin nada a la vista
        /// seleccionado, se selecciona «un jugador».
        /// </summary>
        void TickMainMenuSelection()
        {
            if (!singleButton || TopPanel() != panels.MainPanel) return;
            var es = EventSystem.current;
            if (!es) return;
            var sel = es.currentSelectedGameObject;
            if (sel && sel.activeInHierarchy && sel.transform.IsChildOf(panels.MainPanel.transform)) return;
            singleButton.CanMakeSound = false;
            es.SetSelectedGameObject(singleButton.gameObject);
            singleButton.CanMakeSound = true;
        }

        bool IsSinglePlayerPanel(Panel p) =>
            p && p != singleScreen.Panel && p != panels.ExitPanel && !mainMenuTargets.Contains(p) && !p.GetComponent<Ui.KitScreen>();

        Selectable ModeButton(GameModeManager.GAME_MODES mode)
        {
            switch (mode)
            {
                case GameModeManager.GAME_MODES.CAREER: return singleModes[0];
                case GameModeManager.GAME_MODES.TIME_ATTACK: return singleModes[1];
                case GameModeManager.GAME_MODES.CUSTOM: return singleModes[2];
                case GameModeManager.GAME_MODES.DAILY:
                case GameModeManager.GAME_MODES.WEEKLY: return singleModes[3];
                case GameModeManager.GAME_MODES.FREEROAM: return singleModes[4];
                default: return null;
            }
        }

        /// <summary>
        /// Lee a qué pantallas llevan los botones que quedan en el menú principal (los argumentos de
        /// sus acciones guardadas en la escena), para no confundirlas con las de un modo.
        /// </summary>
        void CollectMainMenuTargets(Transform column)
        {
            mainMenuTargets.Clear();
            foreach (Transform child in column)
            {
                var button = child.GetComponent<Button>();
                if (!button) continue;
                var calls = Traverse.Create(button.onClick).Field("m_PersistentCalls").Field("m_Calls").GetValue<IList>();
                if (calls == null) continue;
                foreach (var call in calls)
                {
                    var arg = Traverse.Create(call).Field("m_Arguments").Field("m_ObjectArgument").GetValue<Object>();
                    Panel target = null;
                    if (arg is Panel p) target = p;
                    else if (arg is GameObject go) target = go.GetComponent<Panel>();
                    else if (arg is Component c) target = c.GetComponent<Panel>();
                    if (target) mainMenuTargets.Add(target);
                }
            }
            Plugin.Log.LogInfo($"Main menu screens kept out of 'un jugador': {mainMenuTargets.Count}.");
        }
    }
}
