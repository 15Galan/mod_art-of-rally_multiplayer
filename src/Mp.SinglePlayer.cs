using System.Collections.Generic;
using UnityEngine;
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

        void ResetSinglePlayerRefs()
        {
            singleScreen = null;
            singleButton = null;
            singleModes.Clear();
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
            // El menú principal selecciona siempre su primer botón al abrirse (era «carrera»).
            main.FirstSelected = singleButton.gameObject;
            Plugin.Log.LogInfo("Single player modes moved to the 'un jugador' screen.");
            return singleButton;
        }

        void OpenSinglePlayer()
        {
            if (singleScreen) singleScreen.Push(singleModes[0].gameObject);
        }
    }
}
