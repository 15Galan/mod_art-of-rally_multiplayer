using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Parrilla: ocupa el lugar de la pantalla previa del tramo, tras la introducción (o al
    /// saltarla), con la misma cámara del juego. Muestra el tramo y los pilotos en orden de salida;
    /// la salida es automática cuando han llegado todos (tras unos segundos para ver la parrilla)
    /// o, como mucho, a los 30 segundos.
    /// </summary>
    public sealed partial class Mp
    {
        const float GridPreview = 5f;   // segundos viendo la parrilla con todos ya en ella
        const float GridTimeout = 30f;  // como mucho, se sale sin los que no hayan llegado

        KitScreen gridScreen;
        Text gridHeading, gridSub, gridNote;
        readonly List<KitRow> gridRows = new List<KitRow>();
        float gridShownAt = -1f;        // cuándo se abrió la parrilla (-1 = aún no)
        float allArrivedAt = -1f;       // (anfitrión) desde cuándo están todos en la parrilla
        bool gridStarted;               // ya se ha lanzado la salida del juego
        float nextGridRefresh;

        internal bool GridScreenOpen => gridScreen && gridScreen.IsTop;

        /// <summary>¿Es la pantalla previa del tramo del juego? (se sustituye por la parrilla)</summary>
        internal static bool IsPreStagePanel(Panel panel)
        {
            var em = ExistingEventManager();
            return em != null && em.preStageScreen && panel && panel.gameObject == em.preStageScreen.gameObject;
        }

        /// <summary>En lugar de la pantalla previa del juego (al acabar o saltar la introducción).</summary>
        internal void ShowGridScreen()
        {
            var pm = UIManager.Instance.PanelManager;
            if (!Kit.Init(pm)) return;
            if (!gridScreen) BuildGridScreen(pm);
            gridScreen.Panel.IsBasePanel = true; // «atrás» no la cierra
            gridStarted = false;
            allArrivedAt = -1f;
            pm.AddPanelClearHistory(gridScreen.Panel);
            gridShownAt = Time.realtimeSinceStartup;
            nextGridRefresh = 0f;
            Plugin.Log.LogInfo("Parrilla abierta.");
        }

        void BuildGridScreen(PanelManager pm)
        {
            var intro = pm.transform.Find("Stage/Intro");
            var s = KitScreen.Create("Multijugador Parrilla", "parrilla", intro ? intro : pm.transform);
            var col = s.Column;
            gridHeading = Line(col, Kit.TextKind.Body, "", 1000f, 44f);
            gridSub = Line(col, Kit.TextKind.Info, "", 1000f, 36f);
            KitScreen.Space(col, 24f);
            gridRows.Clear();
            for (int i = 0; i < MaxPlayers; i++)
            {
                var row = KitRow.Create(col, false);
                row.SetWidths(60f, 360f, 300f, 200f, 0f);
                gridRows.Add(row);
            }
            KitScreen.Space(col, 24f);
            gridNote = Line(col, Kit.TextKind.Info, "", 900f, 40f);
            gridScreen = s;
        }

        void TickGrid(float now)
        {
            if (!InMpStage || gridShownAt < 0f || gridStarted) return;
            if (GoReceived && LocalPhase < Phase.Finished) { StartFromGrid(); return; }
            if (!gridScreen || !gridScreen.InStack) { RestoreGridCamera(); return; }
            try { TickGridCamera(); }
            catch (System.Exception e) { LogOnce("Cámara de la parrilla: " + e); }
            if (now < nextGridRefresh) return;
            nextGridRefresh = now + 0.25f;
            RefreshGridScreen();
        }

        void RefreshGridScreen()
        {
            var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
            gridHeading.text = AreaManager.GetAreaStringLocalized((AreaManager.Areas)Plan.Area) + "  ·  " + Plan.StageName.ToLower();
            var sub = new List<string>();
            if (stage != null)
            {
                try { sub.Add(stage.GetRoadSurfacesString().ToLower()); } catch { }
                try { sub.Add(stage.GetFormattedStageDistance().ToLower()); } catch { }
            }
            sub.Add(Location.GetWeatherString((ConditionTypes.Weather)Plan.Weather).ToLower());
            if (!Plan.Collisions) sub.Add("sin colisiones");
            gridSub.text = string.Join("  ·  ", sub);

            // Pilotos en orden de salida.
            int arrived = 0, total = 0;
            for (int i = 0; i < gridRows.Count; i++)
            {
                var row = gridRows[i];
                if (i >= Plan.Grid.Count) { row.gameObject.SetActive(false); continue; }
                var id = new Steamworks.CSteamID(Plan.Grid[i]);
                bool here = id == Me || Peers.ContainsKey(id.m_SteamID);
                row.gameObject.SetActive(here);
                if (!here) continue;
                var phase = PhaseOf(id);
                string car = id == Me ? GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar?.name?.ToLower()
                    : CarNameOf(Peers[id.m_SteamID].CarPrefab);
                total++;
                if (phase >= Phase.PreStage) arrived++;
                row.Highlight = id == Me;
                row.Set((i + 1).ToString(), NameOf(id), car ?? "", GridStateText(phase));
            }

            float left = Mathf.Max(0f, gridShownAt + GridTimeout - Time.realtimeSinceStartup);
            gridNote.text = arrived < total
                ? "Esperando a los demás pilotos (" + arrived + "/" + total + ")…" + (IsHost ? "  La salida será en " + Mathf.CeilToInt(left) + " s como mucho." : "")
                : "¡Todos en la parrilla! La salida es en unos segundos.";
        }

        static string GridStateText(Phase p)
        {
            switch (p)
            {
                case Phase.Menu:
                case Phase.Setup:
                case Phase.Garage: return "cargando";
                case Phase.Loading: return "llegando";
                case Phase.PreStage:
                case Phase.Ready: return "en la parrilla";
                case Phase.Racing: return "en carrera";
                case Phase.Finished: return "en meta";
                case Phase.Dnf: return "abandona";
            }
            return "";
        }

        /// <summary>
        /// Anfitrión: salida unos segundos después de que estén todos en la parrilla (para que el
        /// último también la vea) o al agotarse el tiempo de espera.
        /// </summary>
        bool HostGridDue(float now)
        {
            if (gridShownAt < 0f) return false;
            if (now >= gridShownAt + GridTimeout) return true;
            bool all = true;
            foreach (var id in Participants())
                if (IsComing(id) && PhaseOf(id) < Phase.PreStage) { all = false; break; }
            if (!all) { allArrivedAt = -1f; return false; }
            if (allArrivedAt < 0f) allArrivedAt = now;
            return now >= Mathf.Max(allArrivedAt, gridShownAt) + GridPreview;
        }

        /// <summary>
        /// Con la orden de salida, lo mismo que «empezar» en la pantalla previa del juego: la espera
        /// de salida con su cuenta atrás, sincronizada por SyncedStartPatch.
        /// </summary>
        void StartFromGrid()
        {
            gridStarted = true;
            RestoreGridCamera(); // la salida y la carrera, con tu coche
            try
            {
                if (gridScreen) gridScreen.Panel.IsBasePanel = false;
                GameEntryPoint.EventManager.preStageScreen.StartStageIgnoreRepairs();
            }
            catch (System.Exception e) { Plugin.Log.LogError("Salida desde la parrilla: " + e); }
        }

        /// <summary>Abandona sin salir del tramo.</summary>
        void AbandonAndSpectate()
        {
            if (LocalPhase >= Phase.Finished) return;
            OnLocalFinished(true);
            Plugin.Log.LogInfo("Abandono (espectador).");
        }

        /// <summary>Abandona y vuelve a la sala.</summary>
        void AbandonAndLeave()
        {
            if (LocalPhase < Phase.Finished) OnLocalFinished(true);
            Plugin.Log.LogInfo("Abandono: vuelta a la sala.");
            try { CarMaterialManager.DisableDirtLock(); } catch { }
            Time.timeScale = 1f;
            SceneLoader.LoadLevel(MainMenuScene);
        }
    }
}
