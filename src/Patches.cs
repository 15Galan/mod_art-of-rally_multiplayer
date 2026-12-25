using System;
using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ArtOfRallyMultijugador
{
    /// <summary>Coloca el coche en su casilla de parrilla al empezar el tramo.</summary>
    [HarmonyPatch(typeof(EventManager), nameof(EventManager.DoCarPositioning))]
    internal static class GridPositionPatch
    {
        static void Postfix(EventManager __instance)
        {
            try
            {
                var mp = Mp.I;
                if (mp == null || !(__instance is StageSceneManager)) return;
                if (!mp.MyGridPose(out Vector3 ground, out Quaternion rot)) return;
                Grid.Apply(__instance.playerManager, ground, rot);
                Plugin.Log.LogInfo($"Parrilla: casilla {mp.Plan.SlotOf(mp.Me.m_SteamID) + 1} de {mp.Plan.Grid.Count} en {ground}.");
            }
            catch (Exception e) { Plugin.Log.LogError("Parrilla: " + e); }
        }
    }

    /// <summary>Al reiniciar el tramo, volver también a la casilla de parrilla.</summary>
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.ResetCarPositionToStart))]
    internal static class GridRestartPatch
    {
        static void Postfix(PlayerManager __instance)
        {
            try
            {
                if (Mp.I != null && Mp.I.MyGridPose(out Vector3 ground, out Quaternion rot)) Grid.Apply(__instance, ground, rot);
            }
            catch (Exception e) { Plugin.Log.LogError("Parrilla (reinicio): " + e); }
        }
    }

    /// <summary>
    /// Pantalla previa: tras pulsar "empezar", espera a que todos estén listos y a la señal
    /// del anfitrión antes de lanzar la cuenta atrás del juego.
    /// </summary>
    [HarmonyPatch(typeof(PreStageScreen), nameof(PreStageScreen.TransitionToRacing))]
    internal static class SyncedStartPatch
    {
        static bool Prefix(PreStageScreen __instance, ref IEnumerator __result)
        {
            var mp = Mp.I;
            if (mp == null || !mp.RaceActive || mp.Plan == null || !mp.InRoom) return true;
            __result = Synced(__instance, mp);
            return false;
        }

        static IEnumerator Synced(PreStageScreen screen, Mp mp)
        {
            var hud = GameEntryPoint.EventManager.hudManager;
            hud.FadeScreenIn(0.05f);
            yield return new WaitForSecondsRealtime(0.75f);
            hud.FadeScreenOut(0.25f);
            yield return new WaitForSecondsRealtime(0.45f);

            mp.MarkLocalReady();
            mp.WaitingForStart = true;
            while (mp.InRoom && mp.RaceActive && !mp.GoReceived) yield return null;
            while (mp.InRoom && mp.GoReceived && Time.realtimeSinceStartup < mp.GoAt) yield return null;
            mp.WaitingForStart = false;
            yield return screen.StartCoroutine(screen.countdownTimer.Overview());
        }
    }

    /// <summary>Meta o abandono.</summary>
    [HarmonyPatch(typeof(StageSceneManager), nameof(StageSceneManager.OnEventOver))]
    internal static class FinishPatch
    {
        static void Postfix(bool isTerminalDamage)
        {
            try { Mp.I?.OnLocalFinished(isTerminalDamage); }
            catch (Exception e) { Plugin.Log.LogError("Meta: " + e); }
        }
    }

    /// <summary>El anfitrión confirma tramo/clima/categoría en el menú de contrarreloj.</summary>
    [HarmonyPatch(typeof(CustomButtonEvents_TimeChaser), nameof(CustomButtonEvents_TimeChaser.OnSubmit))]
    internal static class StageConfirmPatch
    {
        static void Postfix()
        {
            try { Mp.I?.OnHostStageConfirmed(); }
            catch (Exception e) { Plugin.Log.LogError("Plan: " + e); }
        }
    }

    /// <summary>Se va a cargar el tramo.</summary>
    [HarmonyPatch(typeof(RallyManager), nameof(RallyManager.LoadFirstStage))]
    internal static class LoadStagePatch
    {
        static void Prefix()
        {
            try { Mp.I?.OnLoadFirstStage(); }
            catch (Exception e) { Plugin.Log.LogError("Carga: " + e); }
        }
    }

    /// <summary>
    /// En el garaje multijugador tu coche no gira: con la cámara de la escena se descolocaría. Se
    /// salta el giro del juego en lugar de deshacerlo después (eso lo hacía vibrar).
    /// </summary>
    [HarmonyPatch(typeof(CarChooserManager), "Update")]
    internal static class CarRotationPatch
    {
        static bool Prefix() => !(Mp.I != null && Mp.I.GarageScreenOpen);
    }

    /// <summary>En multijugador no se carga ningún fantasma.</summary>
    [HarmonyPatch(typeof(GhostManager), nameof(GhostManager.InitializeGhost))]
    internal static class NoGhostPatch
    {
        static bool Prefix() => !(Mp.I != null && Mp.I.InMpStage);
    }

    /// <summary>
    /// Los tiempos de una carrera multijugador no se suben a la clasificación online de la
    /// contrarreloj (con parrilla y colisiones no serían comparables) ni cuentan como récord.
    /// </summary>
    [HarmonyPatch(typeof(StageTimerManager), "UploadScoreToLeaderboard")]
    internal static class NoLeaderboardPatch
    {
        static bool Prefix()
        {
            if (Mp.I == null || !Mp.I.InMpStage) return true;
            Plugin.Log.LogInfo("Carrera multijugador: el tiempo no se sube a la clasificación.");
            return false;
        }
    }

    /// <summary>
    /// En multijugador, al acabar (o saltar) la introducción se abre la parrilla del mod en lugar de
    /// la pantalla previa del juego, y al terminar, los resultados en lugar de su fin de tramo.
    /// </summary>
    [HarmonyPatch(typeof(PanelManager), nameof(PanelManager.AddPanelClearHistory))]
    internal static class GridScreenPatch
    {
        static bool Prefix(Panel panel)
        {
            var mp = Mp.I;
            if (mp == null || !mp.InMpStage) return true;
            try
            {
                if (Mp.IsPreStagePanel(panel)) { mp.ShowGridScreen(); return false; }
                if (Mp.IsPostStagePanel(panel)) { mp.ShowResultsScreen(); return false; }
            }
            catch (Exception e) { Plugin.Log.LogError("Parrilla o resultados: " + e); }
            return true;
        }
    }

    /// <summary>
    /// En multijugador, los títulos del tramo (menú de pausa, etc.) separan con «·» en lugar de
    /// «|»: el título ya va en negrita y queda más limpio, como en las pantallas del mod.
    /// </summary>
    [HarmonyPatch(typeof(StagePanelTitleControl))]
    internal static class TitleSeparatorPatch
    {
        [HarmonyPrefix, HarmonyPatch(nameof(StagePanelTitleControl.SetHeading))]
        static void Heading(ref string text) => Fix(ref text);

        [HarmonyPrefix, HarmonyPatch(nameof(StagePanelTitleControl.SetSubHeading))]
        static void SubHeading(ref string text) => Fix(ref text);

        static void Fix(ref string text)
        {
            if (Mp.I != null && Mp.I.InMpStage && text != null) text = text.Replace(" | ", "  ·  ");
        }
    }

    /// <summary>
    /// Las casillas de atrás quedan detrás del punto de salida, donde el juego cree que vas marcha
    /// atrás o fuera de la carretera y recoloca el coche. Mientras se esté en la zona de parrilla no
    /// se comprueba; al pasar el punto de salida vuelve la comprobación normal.
    /// </summary>
    [HarmonyPatch(typeof(OutOfBoundsManager), "FixedUpdate")]
    internal static class GridOutOfBoundsPatch
    {
        static bool Prefix()
        {
            try
            {
                var mp = Mp.I;
                if (mp == null || !mp.InMpStage) return true;
                var car = Mp.ExistingEventManager()?.playerManager?.PlayerObject;
                return !(car && Grid.InGridZone(car.transform.position, mp.Plan.Forward));
            }
            catch { return true; }
        }
    }

    /// <summary>
    /// Al abandonar o quedarse fuera de tiempo, el mod termina tu tramo como un daño terminal: la
    /// animación final dice entonces «abandono» o «fuera de tiempo» en lugar de «daño terminal».
    /// </summary>
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.OnStageOver))]
    internal static class EndTitlePatch
    {
        static void Postfix(HudManager __instance)
        {
            var mp = Mp.I;
            if (mp == null || mp.EndTitle == null) return;
            try { if (mp.InMpStage && __instance.TimeText) __instance.TimeText.text = mp.EndTitle; }
            catch (Exception e) { Plugin.Log.LogError("Título del final: " + e); }
            mp.EndTitle = null;
        }
    }

    /// <summary>Menú de pausa multijugador, en cuanto el juego ha preparado el suyo.</summary>
    [HarmonyPatch(typeof(PauseScreen), "Start")]
    internal static class PauseScreenPatch
    {
        static void Postfix(PauseScreen __instance)
        {
            try { Mp.I?.PatchPauseScreen(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Pausa: " + e); }
        }
    }

    /// <summary>
    /// Al terminar, el juego reproduce tu carrera de fondo con sus cámaras: en multijugador tu
    /// coche aparecería otra vez en el tramo junto a los demás y sus cámaras quitarían el sitio a
    /// las del espectador. Se pasa al estado «terminado» del juego: tu coche queda quieto donde
    /// terminaste (en «repetición» el juego lo seguiría moviendo) y el tiempo vuelve a ir normal
    /// (la animación de meta lo deja a cámara lenta y es la repetición la que lo restablece).
    /// </summary>
    [HarmonyPatch(typeof(ReplayManager), nameof(ReplayManager.StartReplay))]
    internal static class NoReplayPatch
    {
        static bool Prefix(bool isResuming)
        {
            if (isResuming || Mp.I == null || !Mp.I.InMpStage) return true;
            try
            {
                GameEntryPoint.EventManager.status = EventStatusEnums.EventStatus.FINISHED;
                Time.timeScale = 1f;
                GameEntryPoint.EventManager.hudManager.HideReplayHud();
                ControlSchemeManager.EnableUIMap(enabled: true);
                Plugin.Log.LogInfo("Carrera multijugador: sin repetición de fondo.");
                return false;
            }
            catch (Exception e) { Plugin.Log.LogError("Repetición: " + e); return true; }
        }
    }

    /// <summary>En multijugador la pausa no detiene la carrera: ver Mp.SetMpPaused.</summary>
    [HarmonyPatch(typeof(EventManager), nameof(EventManager.ToggleStagePaused))]
    internal static class MpPausePatch
    {
        static bool Prefix(EventManager __instance, Panel tempPanel)
        {
            var mp = Mp.I;
            if (mp == null || !mp.InMpStage || __instance.status != EventStatusEnums.EventStatus.UNDERWAY) return true;
            try { mp.SetMpPaused(!mp.MpPaused, tempPanel); return false; }
            catch (Exception e) { Plugin.Log.LogError("Pausa: " + e); return true; }
        }
    }
}
