using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Menú de pausa del juego en una carrera multijugador: no detiene la carrera (los demás siguen
    /// corriendo), mantiene sus opciones útiles (seguir, recuperar coche, ajustes…) y cambia
    /// «reiniciar», «salir al menú» y el modo foto por «abandonar y salir».
    /// </summary>
    public sealed partial class Mp
    {
        PauseScreen pausePatched;
        Button pauseSpectate, pauseLeave;
        float nextPauseNav;

        /// <summary>Menú de pausa abierto sin detener la carrera.</summary>
        internal bool MpPaused;

        void TickPause(float now)
        {
            var em = ExistingEventManager();
            var pause = em?.pauseScreen;
            // Si el menú se ha cerrado por otro camino («atrás»), se vuelve a conducir.
            // Si el tramo ha terminado mientras tanto, el juego ya ha puesto sus controles de menú.
            if (MpPaused && (em == null || em.status != EventStatusEnums.EventStatus.UNDERWAY)) MpPaused = false;
            else if (MpPaused && UIManager.Instance.PanelManager.IsPanelStackEmpty()) SetMpPaused(false, null);
            // Se prepara tras su Start (la primera vez que se abre), ver PauseScreenPatch.
            if (!pause || !InMpStage || pause != pausePatched) return;
            // El juego retoca la navegación (p. ej. al aparecer «reparar pinchazo»): se rehace en orden.
            if (now < nextPauseNav || !pause.gameObject.activeInHierarchy) return;
            nextPauseNav = now + 0.25f;
            pauseSpectate.interactable = LocalPhase < Phase.Finished;
            var items = new List<Selectable>();
            foreach (Transform t in pause.RetireButton.transform.parent)
            {
                var s = t.GetComponent<Selectable>();
                if (s && t.gameObject.activeSelf) items.Add(s);
            }
            KitScreen.LinkVertical(items);
        }

        /// <summary>
        /// Tras el Start del menú de pausa: antes, su propio código para ocultar botones fallaría al
        /// no encontrar «salir al menú» y el menú quedaría sin preparar.
        /// </summary>
        internal void PatchPauseScreen(PauseScreen pause)
        {
            if (!InMpStage || pause == pausePatched) return;
            pausePatched = pause;
            var quit = pause.RetireButton;
            pauseSpectate = CloneButton(quit, "MP abandonar y espectar", "abandonar y espectar", () => AbandonFromPause(pause, false));
            pauseLeave = CloneButton(quit, "MP abandonar y salir", "abandonar y salir", () => AbandonFromPause(pause, true));
            // Espectar necesita las cámaras del modo espectador (feat/modo-espectador): oculto hasta entonces.
            pauseSpectate.gameObject.SetActive(false);
            // Reiniciar desincronizaría la carrera; salir al menú lo cubre «abandonar y salir».
            pause.RestartButton.gameObject.SetActive(false);
            // El modo foto congela la escena.
            var photo = quit.transform.parent.Find("PhotoMode (Button)");
            if (photo) photo.gameObject.SetActive(false);
            quit.gameObject.SetActive(false);
            Plugin.Log.LogInfo("Menú de pausa multijugador preparado.");
        }

        /// <summary>
        /// En lugar de ToggleStagePaused: abre o cierra el menú y cambia los controles entre menú y
        /// conducción, pero el tramo sigue en marcha (cronómetro, física, repetición y los demás).
        /// </summary>
        internal void SetMpPaused(bool paused, Panel panel)
        {
            if (paused == MpPaused) return;
            MpPaused = paused;
            var em = GameEntryPoint.EventManager;
            var pm = UIManager.Instance.PanelManager;
            if (paused)
            {
                ControlSchemeManager.EnableUIMap(enabled: true);
                if (panel) pm.AddPanelClearHistory(panel);
                VibrationSingleton.instance.Pause();
                em.hudManager.HideStageHud();
                em.hudManager.HideCountdownHud();
            }
            else
            {
                var pause = em.pauseScreen ? em.pauseScreen.GetComponent<Panel>() : null;
                if (!pm.IsPanelStackEmpty() && pm.Peek() == pause) pm.GoBack();
                ControlSchemeManager.EnableDefaultMap(enabled: true);
                VibrationSingleton.instance.UnPause();
                if (em.status == EventStatusEnums.EventStatus.UNDERWAY) em.hudManager.ShowStageHud();
            }
        }

        static Button CloneButton(Button template, string name, string text, System.Action onClick)
        {
            var go = Object.Instantiate(template.gameObject, template.transform.parent);
            go.name = name;
            go.transform.SetSiblingIndex(template.transform.GetSiblingIndex());
            var label = go.transform.Find("LabelText");
            if (label)
            {
                var loc = label.GetComponent<I2.Loc.Localize>();
                if (loc) Object.DestroyImmediate(loc); // si no, el juego volvería a poner su texto
                label.GetComponent<Text>().text = text;
            }
            var b = go.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(() => onClick());
            go.SetActive(true);
            return b;
        }

        void AbandonFromPause(PauseScreen pause, bool leave)
        {
            if (leave) { AbandonAndLeave(); return; }
            if (LocalPhase >= Phase.Finished) return;
            // Como un daño terminal del juego: se queda en el tramo y termina su carrera.
            try
            {
                pause.Resume();
                GameEntryPoint.EventManager.OnEventOver(true);
            }
            catch (System.Exception e) { Plugin.Log.LogError("Abandono: " + e); }
            AbandonAndSpectate(); // por si el juego no ha avisado del final
        }
    }
}
