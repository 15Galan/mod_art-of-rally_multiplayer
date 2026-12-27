using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Opciones del rally por etapas: país, número de tramos y la lista de tramos, además de
    /// categoría, colisiones y nivel de daño. Al pulsar un tramo de la lista se abre su pantalla,
    /// con tramo, sentido y meteorología.
    /// De momento solo la ve el anfitrión y todavía no pone en marcha el rally.
    /// </summary>
    public sealed partial class Mp
    {
        static readonly string[] WayTexts = { RandomText, "normal", "inverso" };

        RallyConditions rally;
        KitScreen rallyScreen, rallyStageScreen;
        Text rallyInfo, rallyStageCardText;
        KitSelector rallyArea, rallyCount, rallyClass, rallyCollisions, rallyDamage;
        KitSelector rallyStageScene, rallyStageWay, rallyStageWeather;
        KitList rallyStages;
        KitButton rallyGo, rallyBack, rallyStageDone;
        KitStageCard rallyStageCard;
        readonly List<int> rallyAreaVals = new List<int>(), rallyClassVals = new List<int>(),
            rallyStageSceneVals = new List<int>(), rallyStageWeatherVals = new List<int>();
        int rallyEditIndex;
        bool rallyDirty;
        string rallyNavKey, rallyStageNavKey;
        float nextRallyRefresh;

        internal bool RallyScreenOpen => rallyScreen && rallyScreen.IsTop;
        internal bool RallyStageScreenOpen => rallyStageScreen && rallyStageScreen.IsTop;

        void BuildRallyScreen()
        {
            if (rallyScreen) return;
            var s = KitScreen.Create("Multiplayer Rally", "rally por etapas");
            var col = s.Column;
            rallyInfo = Line(col, Kit.TextKind.Info, "", 1000f, 40f);
            KitScreen.Space(col, 20f);
            rallyArea = KitSelector.Create(col, "país", null, 0, i => EditRally(r => r.Area = rallyAreaVals[i]));
            var counts = new List<string>();
            for (int i = 1; i <= RallyConditions.MaxStages; i++) counts.Add(i.ToString());
            rallyCount = KitSelector.Create(col, "tramos", counts, RallyConditions.DefaultStages - 1,
                i => EditRally(r => r.SetStageCount(i + 1)));
            KitScreen.Space(col, 10f);
            rallyStages = KitList.Create(col, "Stages", 900f, 6);
            KitScreen.Space(col, 10f);
            rallyClass = KitSelector.Create(col, "categoría", null, 0, i => EditRally(r => r.CarClass = rallyClassVals[i]));
            rallyCollisions = KitSelector.Create(col, "colisiones", new[] { "sí", "no" }, 0, i => EditRally(r => r.Collisions = i == 0));
            rallyDamage = KitSelector.Create(col, "nivel de daño", DamageLevelNames(), RallyConditions.DefaultDamage,
                i => EditRally(r => r.Damage = i));
            KitScreen.Space(col, 30f);
            rallyGo = KitButton.Create(col, "elegir coche", () => { });
            rallyBack = KitButton.Create(col, "volver a la sala", () => rallyScreen.Close());

            s.Pushed = () => { rallyDirty = true; rallyNavKey = null; };
            rallyScreen = s;
        }

        /// <summary>Los niveles de daño del juego, con sus textos (ninguno, leve, normal, alto, extremo).</summary>
        static List<string> DamageLevelNames()
        {
            var names = new List<string>();
            foreach (var n in SelectableStringLists.DamageLevelList) names.Add(n.ToLower());
            return names;
        }

        void ShowRallyScreen()
        {
            if (!IsHost) return;
            // La primera vez parte de las condiciones de la carrera rápida.
            if (rally == null)
                rally = new RallyConditions { Area = Conditions.Area, CarClass = Conditions.CarClass, Collisions = Conditions.Collisions };
            NormalizeRally(rally);
            BuildRallyScreen();
            if (rallyScreen.IsTop) return;
            rallyDirty = true;
            RefreshRallyScreen();
            rallyScreen.Push(rallyArea.gameObject);
        }

        void EditRally(System.Action<RallyConditions> edit)
        {
            if (!IsHost || rally == null) return;
            edit(rally);
            NormalizeRally(rally);
            rallyDirty = true;
        }

        /// <summary>
        /// Deja el rally en valores válidos: un país que tengan todos, y tramos y climas de ese país
        /// (con el país aleatorio, todos aleatorios).
        /// </summary>
        void NormalizeRally(RallyConditions r)
        {
            var areas = RaceConditions.AreasIn(CommonAreas());
            if (r.Area != RaceConditions.Random && !areas.Contains(r.Area))
                r.Area = areas.Count > 0 ? areas[0] : RaceConditions.Random;
            var weathers = r.StagesForcedRandom ? null : RaceConditions.WeathersOf(r.Area);
            foreach (var st in r.Stages)
            {
                if (r.StagesForcedRandom) { st.Scene = RaceConditions.Random; st.Weather = RaceConditions.Random; continue; }
                if (st.Scene != RaceConditions.Random && RaceConditions.FindStage(r.Area, st.Scene, true) == null)
                    st.Scene = RaceConditions.Random;
                if (st.Weather != RaceConditions.Random && !weathers.Contains((ConditionTypes.Weather)st.Weather))
                    st.Weather = RaceConditions.Random;
            }
        }

        void TickRallyScreen()
        {
            bool main = rallyScreen && rallyScreen.InStack, stage = rallyStageScreen && rallyStageScreen.InStack;
            if (!main && !stage) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextRallyRefresh && !rallyDirty) return;
            nextRallyRefresh = now + 0.25f;
            // Un piloto nuevo sin algún DLC puede dejar un país imposible.
            if (rally != null) NormalizeRally(rally);
            if (stage) RefreshRallyStageScreen();
            if (main) RefreshRallyScreen();
        }

        void RefreshRallyScreen()
        {
            var r = rally;
            if (r == null) return;
            bool enough = Members().Count >= 2;
            rallyInfo.text = enough ? "En desarrollo: todavía no se puede empezar el rally." : "Hacen falta al menos 2 pilotos.";
            rallyGo.SetEnabled(false);

            int n = r.Stages.Count;
            if (rallyDirty)
            {
                rallyDirty = false;
                // País: los que tienen todos.
                var areas = RaceConditions.AreasIn(CommonAreas());
                var names = new List<string> { RandomText };
                rallyAreaVals.Clear(); rallyAreaVals.Add(RaceConditions.Random);
                foreach (var a in areas) { rallyAreaVals.Add(a); names.Add(AreaManager.GetAreaStringLocalized((AreaManager.Areas)a)); }
                rallyArea.SetOptions(names, Mathf.Max(0, rallyAreaVals.IndexOf(r.Area)));
                rallyCount.SetIndex(n - 1);

                rallyStages.Resize(n, true);
                for (int i = 0; i < n; i++)
                {
                    var st = r.Stages[i];
                    var row = rallyStages.Rows[i];
                    row.SetWidths(50f, 400f, 160f, 240f, 0f);
                    row.Set((i + 1).ToString(), RallyStageName(r, st), WayTexts[(int)st.Way], RallyWeatherName(st.Weather));
                    int index = i;
                    row.Submitted = () => ShowRallyStageScreen(index);
                    row.interactable = true;
                }

                names = new List<string> { RandomText };
                rallyClassVals.Clear(); rallyClassVals.Add(RaceConditions.Random);
                var classes = CarManager.GetClassStrings();
                for (int i = 0; i < classes.Count; i++) { rallyClassVals.Add(i); names.Add(classes[i]); }
                rallyClass.SetOptions(names, Mathf.Max(0, rallyClassVals.IndexOf(r.CarClass)));
                rallyCollisions.SetIndex(r.Collisions ? 0 : 1);
                rallyDamage.SetIndex(r.Damage);
            }

            string navKey = n + "|" + rallyGo.interactable;
            if (navKey == rallyNavKey) return;
            rallyNavKey = navKey;
            var nav = new List<Selectable> { rallyArea, rallyCount };
            for (int i = 0; i < n; i++) nav.Add(rallyStages.Rows[i]);
            nav.AddRange(new Selectable[] { rallyClass, rallyCollisions, rallyDamage, rallyGo, rallyBack });
            KitScreen.LinkVertical(nav);
        }

        static string RallyStageName(RallyConditions r, RallyStage st)
        {
            if (st.Scene == RaceConditions.Random) return RandomText;
            var found = RaceConditions.FindStage(r.Area, st.Scene, true);
            return found != null ? found.Name.ToLower() : RandomText;
        }

        static string RallyWeatherName(int weather) =>
            weather == RaceConditions.Random ? RandomText : Location.GetWeatherString((ConditionTypes.Weather)weather).ToLower();

        // ------------------------------------------------------------- un tramo

        void BuildRallyStageScreen()
        {
            if (rallyStageScreen) return;
            var s = KitScreen.Create("Multiplayer Rally Stage", "tramo");
            var col = s.Column;
            KitScreen.Space(col, 60f);
            rallyStageScene = KitSelector.Create(col, "tramo", null, 0, i => EditRallyStage(st => st.Scene = rallyStageSceneVals[i]));
            rallyStageWay = KitSelector.Create(col, "sentido", WayTexts, 0, i => EditRallyStage(st => st.Way = (RaceConditions.Direction)i));
            rallyStageWeather = KitSelector.Create(col, "meteorología", null, 0, i => EditRallyStage(st => st.Weather = rallyStageWeatherVals[i]));
            KitScreen.Space(col, 30f);
            rallyStageDone = KitButton.Create(col, "hecho", () => rallyStageScreen.Close());
            rallyStageCard = SideStageCard(s, out rallyStageCardText);
            s.Pushed = () => rallyStageNavKey = null;
            s.Popped = () => rallyDirty = true;
            rallyStageScreen = s;
        }

        void ShowRallyStageScreen(int index)
        {
            if (!IsHost || rally == null || index < 0 || index >= rally.Stages.Count) return;
            rallyEditIndex = index;
            BuildRallyStageScreen();
            if (rallyStageScreen.IsTop) return;
            rallyStageScreen.Title.text = "tramo " + (index + 1);
            RefreshRallyStageScreen();
            rallyStageScreen.Push(rally.StagesForcedRandom ? rallyStageWay.gameObject : rallyStageScene.gameObject);
        }

        void EditRallyStage(System.Action<RallyStage> edit)
        {
            if (!IsHost || rally == null || rallyEditIndex >= rally.Stages.Count) return;
            edit(rally.Stages[rallyEditIndex]);
            NormalizeRally(rally);
            rallyDirty = true;
            RefreshRallyStageScreen();
        }

        void RefreshRallyStageScreen()
        {
            var r = rally;
            if (r == null || rallyEditIndex >= r.Stages.Count) return;
            var st = r.Stages[rallyEditIndex];
            bool forced = r.StagesForcedRandom;

            var names = new List<string> { RandomText };
            rallyStageSceneVals.Clear(); rallyStageSceneVals.Add(RaceConditions.Random);
            var weatherNames = new List<string> { RandomText };
            rallyStageWeatherVals.Clear(); rallyStageWeatherVals.Add(RaceConditions.Random);
            if (!forced)
            {
                foreach (var s in RaceConditions.ScenesOf(r.Area)) { rallyStageSceneVals.Add(s.SceneConstant); names.Add(s.Name.ToLower()); }
                foreach (var w in RaceConditions.WeathersOf(r.Area)) { rallyStageWeatherVals.Add((int)w); weatherNames.Add(Location.GetWeatherString(w).ToLower()); }
            }
            rallyStageScene.SetOptions(names, Mathf.Max(0, rallyStageSceneVals.IndexOf(st.Scene)));
            rallyStageWeather.SetOptions(weatherNames, Mathf.Max(0, rallyStageWeatherVals.IndexOf(st.Weather)));
            rallyStageWay.SetIndex((int)st.Way);
            // Con el país aleatorio, tramo y clima también lo son: en gris, sin poder elegirlos.
            rallyStageScene.interactable = rallyStageWeather.interactable = !forced;

            Stage stage = null;
            if (!forced && st.Scene != RaceConditions.Random && st.Way != RaceConditions.Direction.Random)
            {
                var found = RaceConditions.FindStage(r.Area, st.Scene, st.Way == RaceConditions.Direction.Forward);
                if (found != null)
                    stage = new Stage(found) { Weather = st.Weather == RaceConditions.Random ? ConditionTypes.Weather.None : (ConditionTypes.Weather)st.Weather };
            }
            rallyStageCard.Show(stage);
            rallyStageCardText.gameObject.SetActive(stage == null);
            rallyStageCardText.text = forced ? "Tramo sorpresa: con el país aleatorio, se sortea al empezar el rally."
                : st.Scene == RaceConditions.Random ? "Tramo sorpresa: se sortea al empezar el rally."
                : "Sentido sorpresa: se sortea al empezar el rally.";

            string navKey = forced.ToString();
            if (navKey == rallyStageNavKey) return;
            rallyStageNavKey = navKey;
            KitScreen.LinkVertical(new Selectable[] { rallyStageScene, rallyStageWay, rallyStageWeather, rallyStageDone });
        }
    }
}
