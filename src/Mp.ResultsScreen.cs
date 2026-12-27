using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using Steamworks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Resultados: en lugar de la pantalla de fin de tramo del juego. Clasificación en directo
    /// (tiempo y diferencia con el primero; quien sigue corriendo, con su progreso) hasta que se
    /// cierra la carrera, y después «otra carrera» y «volver a la sala».
    /// </summary>
    public sealed partial class Mp
    {
        KitScreen resultsScreen;
        Text resultsHeading, resultsSub, resultsNote;
        readonly List<KitRow> resultsRows = new List<KitRow>();
        KitButton resultsAgain, resultsBack;
        KitSelector specFollow, specCamera, resultsView;
        string specOptionsKey;
        bool resultsGeneral;        // rally: clasificación general (si no, la del tramo)
        int resultsGeneralFor;      // carrera en la que ya se pasó sola a la general
        bool againAfterMenu;        // (anfitrión) al llegar al menú, a las condiciones
        float nextResultsRefresh;
        string resultsNavKey;

        internal bool ResultsScreenOpen => resultsScreen && resultsScreen.InStack;

        /// <summary>¿Es la pantalla de fin de tramo del juego? (se sustituye por los resultados)</summary>
        internal static bool IsPostStagePanel(Panel panel)
        {
            var em = ExistingEventManager();
            return em != null && em.postStageScreen && panel && panel.gameObject == em.postStageScreen.gameObject;
        }

        internal void ShowResultsScreen()
        {
            var pm = UIManager.Instance.PanelManager;
            if (!Kit.Init(pm)) return;
            if (!resultsScreen) BuildResultsScreen(pm);
            resultsScreen.Panel.IsBasePanel = true; // «atrás» no la cierra
            resultsScreen.Panel.FirstSelected = (IsHost ? resultsAgain : resultsBack).gameObject;
            resultsNavKey = null;
            nextResultsRefresh = 0f;
            RefreshResultsScreen();
            pm.AddPanelClearHistory(resultsScreen.Panel);
            Plugin.Log.LogInfo("Results opened.");
            ReportResultsShown();
        }

        void BuildResultsScreen(PanelManager pm)
        {
            var parent = pm.transform.Find("Stage/StageOver");
            var s = KitScreen.Create("Multiplayer Results", "resultados", parent ? parent : pm.transform);
            var col = s.Column;
            resultsHeading = Line(col, Kit.TextKind.Body, "", 1000f, 44f);
            resultsSub = Line(col, Kit.TextKind.Info, "", 1000f, 36f);
            KitScreen.Space(col, 12f);
            resultsView = KitSelector.Create(col, "clasificación", new[] { "general", "tramo" }, 1, i =>
            {
                resultsGeneral = i == 0;
                nextResultsRefresh = 0f;
            });
            KitScreen.Space(col, 12f);
            resultsRows.Clear();
            for (int i = 0; i < MaxPlayers; i++)
            {
                var row = KitRow.Create(col, false);
                row.SetWidths(60f, 330f, 260f, 170f, 150f);
                resultsRows.Add(row);
            }
            KitScreen.Space(col, 24f);
            resultsNote = Line(col, Kit.TextKind.Info, "", 900f, 40f);
            specFollow = KitSelector.Create(col, "siguiendo", null, 0, i =>
            {
                SpecFollowLeader = i == 0;
                if (i > 0 && i <= SpecIds.Count) SpecTarget = SpecIds[i - 1];
            });
            specCamera = KitSelector.Create(col, "cámara", new[] { "automática", "helicóptero" }, 0, i => SetSpecHeliOnly(i == 1));
            resultsAgain = KitButton.Create(col, "otra carrera", HostAgain);
            resultsBack = KitButton.Create(col, "volver a la sala", LeaveToRoom);
            resultsScreen = s;
        }

        /// <summary>Anfitrión: todos vuelven al menú y él a la pantalla de condiciones (las de antes).</summary>
        void HostAgain()
        {
            if (!IsHost || !RaceOver || Plan == null || (InRally && !Rally.Over)) return;
            Broadcast(Packet.Build(Msg.Again, w => w.Write(Plan.RaceId)), true);
            Plugin.Log.LogInfo("Another race.");
            againAfterMenu = true;
            AbandonAndLeave();
        }

        void OnAgain(int raceId)
        {
            if (Plan == null || Plan.RaceId != raceId || !InMpStage) return;
            AbandonAndLeave(); // el anfitrión abre las condiciones y se ven al llegar a la sala
        }

        /// <summary>Anfitrión de vuelta en la sala tras «otra carrera»: abre las condiciones.</summary>
        void TickAgainInMenu()
        {
            if (!againAfterMenu || !RoomScreenOpen) return;
            againAfterMenu = false;
            if (!IsHost) return;
            if (lastMode == GameModeKind.Rally) HostBeginRallySetup();
            else HostBeginSetup();
        }

        /// <summary>Vuelve al menú (y de ahí a la sala) sin esperar a nadie.</summary>
        void LeaveToRoom()
        {
            if (IsHost && !RaceOver) return; // el anfitrión cierra la carrera: espera a que acabe
            AbandonAndLeave();
        }

        void TickResults(float now)
        {
            if (!InMpStage || !ResultsScreenOpen || now < nextResultsRefresh) return;
            nextResultsRefresh = now + 0.25f;
            RefreshResultsScreen();
        }

        void RefreshResultsScreen()
        {
            var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
            resultsHeading.text = StageHeading();
            var sub = new List<string>();
            if (stage != null)
            {
                try { sub.Add(stage.GetRoadSurfacesString().ToLower()); } catch { }
                try { sub.Add(stage.GetFormattedStageDistance().ToLower()); } catch { }
            }
            sub.Add(Location.GetWeatherString((ConditionTypes.Weather)Plan.Weather).ToLower());
            var classes = CarManager.GetClassStrings();
            if (Plan.CarClass >= 0 && Plan.CarClass < classes.Count) sub.Add(classes[Plan.CarClass]);
            if (!Plan.Collisions) sub.Add("sin colisiones");
            resultsSub.text = string.Join("  ·  ", sub);

            // Rally: al cerrarse el tramo se pasa (una vez) a la general, ya con sus tiempos.
            bool rally = InRally;
            resultsView.gameObject.SetActive(rally);
            if (rally && RaceOver && resultsGeneralFor != Plan.RaceId && Rally.Drivers.Exists(d => d.Times.Count > Rally.Index))
            {
                resultsGeneralFor = Plan.RaceId;
                resultsGeneral = true;
            }
            if (!rally) resultsGeneral = false;
            resultsView.SetIndex(resultsGeneral ? 0 : 1);
            if (resultsGeneral) RefreshGeneralRows();
            else RefreshStageRows();

            float closing = RaceEndCountdown;
            float next = NextStageCountdown;
            resultsNote.text = !RaceOver ? (closing >= 0f ? "Esperando a los demás: la carrera se cierra en " + Mathf.CeilToInt(closing) + " s." : "Esperando a los demás…")
                : !rally ? (IsHost ? "Carrera terminada. Puedes preparar otra." : "Carrera terminada. El anfitrión puede preparar otra.")
                : Rally.Over && HasPodium(Rally) ? (next >= 0f ? "¡Rally terminado! El podio, en " + Mathf.CeilToInt(next) + " s." : "¡Rally terminado! Esperando a que todos vean los resultados…")
                : Rally.Over ? (IsHost ? "Rally terminado. Puedes preparar otro." : "Rally terminado. El anfitrión puede preparar otro.")
                : OutOfRally ? "Has quedado fuera del rally: volverás a la sala al empezar el siguiente tramo."
                : next >= 0f ? "Siguiente tramo en " + Mathf.CeilToInt(next) + " s: " + Rally.Stages[Rally.Index + 1].Name.ToLower() + "."
                : "Esperando a que todos vean los resultados…";

            RefreshSpecSelectors();
            bool rallyOn = rally && !Rally.Over;
            resultsAgain.Text = rally ? "otro rally" : "otra carrera";
            resultsAgain.gameObject.SetActive(IsHost && !(rally && HasPodium(Rally))); // con podio, «otro rally» va en él
            resultsAgain.SetEnabled(RaceOver && !rallyOn);
            resultsBack.Text = rallyOn && !OutOfRally ? "abandonar el rally" : rally && HasPodium(Rally) ? "ver el podio" : "volver a la sala";
            resultsBack.SetEnabled(!IsHost || RaceOver);
            var items = new List<Selectable>();
            if (rally) items.Add(resultsView);
            if (Spectating) { items.Add(specFollow); items.Add(specCamera); }
            if (resultsAgain.gameObject.activeSelf) items.Add(resultsAgain);
            items.Add(resultsBack);
            string key = resultsAgain.gameObject.activeSelf + "|" + rally + "|" + Spectating + "|" + IsHost + "|" + resultsAgain.interactable + "|" + resultsBack.interactable;
            if (key != resultsNavKey)
            {
                resultsNavKey = key;
                KitScreen.LinkVertical(items);
            }
            KeepResultsSelection(items);
        }

        /// <summary>Clasificación del tramo: llegados por tiempo, en carrera por progreso y abandonos.</summary>
        void RefreshStageRows()
        {
            var standings = Standings();
            int leaderMs = standings.Count > 0 && standings[0].phase == Phase.Finished ? standings[0].ms : -1;
            for (int i = 0; i < resultsRows.Count; i++)
            {
                var row = resultsRows[i];
                if (i >= standings.Count) { row.gameObject.SetActive(false); continue; }
                row.gameObject.SetActive(true);
                var s = standings[i];
                string car = s.id == Me ? GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar?.name?.ToLower()
                    : Peers.TryGetValue(s.id.m_SteamID, out var p) ? CarNameOf(p.CarPrefab) : null;
                string time, extra = null;
                if (s.phase == Phase.Finished)
                {
                    time = FormatTime(s.ms);
                    if (leaderMs >= 0 && i > 0) extra = "+" + FormatTime(s.ms - leaderMs);
                }
                else if (s.phase == Phase.Dnf) time = "sin terminar"; // abandono o fuera de tiempo
                else { time = "en carrera"; extra = Mathf.RoundToInt(s.progress * 100f) + " %"; }
                row.Highlight = s.id == Me;
                row.Set(s.phase == Phase.Finished ? (i + 1).ToString() : "–", NameOf(s.id), car ?? "", time, extra);
            }
        }

        /// <summary>
        /// Clasificación general del rally: quienes siguen, por tiempo acumulado, y después quienes
        /// quedaron fuera, con el tramo en que abandonaron. Mientras el tramo sigue abierto ya cuenta
        /// a quienes lo han terminado (y quienes siguen corriendo van detrás, «en carrera»).
        /// </summary>
        void RefreshGeneralRows()
        {
            var info = Rally;
            int k = info.Index;
            var list = new List<(RallyDriver d, long total, int completed, bool outNow, int outAt, bool racing)>();
            foreach (var d in info.Drivers)
            {
                long total = d.Total;
                int completed = d.Completed, outAt = d.Times.IndexOf(-1);
                bool outNow = d.Out, racing = false;
                if (!d.Out && d.Times.Count <= k)
                {
                    // Tramo aún sin cerrar: lo que se sabe de él.
                    var id = new CSteamID(d.Id);
                    var ph = PhaseOf(id);
                    int ms = id == Me ? LocalFinishMs : Peers.TryGetValue(d.Id, out var p) ? p.FinishMs : -1;
                    if (ph == Phase.Finished && ms >= 0) { total += ms; completed++; }
                    else if (ph == Phase.Dnf) { outNow = true; outAt = k; }
                    else racing = true;
                }
                list.Add((d, total, completed, outNow, outAt, racing));
            }
            list.Sort((a, b) =>
            {
                if (a.outNow != b.outNow) return a.outNow ? 1 : -1;
                if (a.completed != b.completed) return b.completed.CompareTo(a.completed);
                return a.outNow ? 0 : a.total.CompareTo(b.total);
            });
            int best = list.Count > 0 && !list[0].outNow ? list[0].completed : -1;
            long leader = best > 0 ? list[0].total : -1;
            for (int i = 0; i < resultsRows.Count; i++)
            {
                var row = resultsRows[i];
                if (i >= list.Count) { row.gameObject.SetActive(false); continue; }
                row.gameObject.SetActive(true);
                var e = list[i];
                var id = new CSteamID(e.d.Id);
                string car = string.IsNullOrEmpty(e.d.Car) ? CarOf(id) : e.d.Car;
                string time, extra = null;
                bool ranked = !e.outNow && !e.racing && e.completed == best;
                if (e.outNow) time = e.outAt >= 0 ? "abandono (tramo " + (e.outAt + 1) + ")" : "fuera del rally";
                else if (e.racing) { time = "en carrera"; if (e.completed > 0) extra = FormatTime((int)e.total); }
                else
                {
                    time = e.completed > 0 ? FormatTime((int)e.total) : "–";
                    if (ranked && leader >= 0 && i > 0) extra = "+" + FormatTime((int)(e.total - leader));
                }
                row.Highlight = id == Me;
                row.Set(ranked || (!e.outNow && !e.racing) ? (i + 1).ToString() : "–", e.d.Name, car ?? "", time, extra);
            }
        }

        /// <summary>
        /// Siempre hay algo elegido: al desactivarse un botón (el anfitrión antes del cierre) o
        /// desaparecer un selector se suelta la selección, y sin ella no se podría hacer nada.
        /// </summary>
        void KeepResultsSelection(List<Selectable> items)
        {
            var es = EventSystem.current;
            if (!es || !resultsScreen.IsTop) return;
            var sel = es.currentSelectedGameObject;
            Selectable first = null;
            foreach (var s in items)
            {
                if (!s || !s.gameObject.activeInHierarchy || !s.interactable) continue;
                if (s.gameObject == sel) return;
                if (!first) first = s;
            }
            if (first) es.SetSelectedGameObject(first.gameObject);
        }

        /// <summary>«siguiendo» y «cámara»: solo mientras se mira a alguien que sigue en el tramo.</summary>
        void RefreshSpecSelectors()
        {
            bool show = Spectating;
            specFollow.gameObject.SetActive(show);
            specCamera.gameObject.SetActive(show);
            if (!show) return;
            var names = new List<string> { "primero" + (SpecFollowLeader ? "  ·  " + NameOf(SpecTarget) : "") };
            foreach (var id in SpecIds) names.Add(NameOf(id));
            string key = string.Join("|", names) + "#" + SpecFollowLeader + SpecTarget.m_SteamID;
            if (key != specOptionsKey)
            {
                specOptionsKey = key;
                specFollow.SetOptions(names, SpecFollowLeader ? 0 : SpecIds.IndexOf(SpecTarget) + 1);
            }
            specCamera.SetIndex(SpecHeliOnly ? 1 : 0);
        }
    }
}
