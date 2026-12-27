using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Pantalla de condiciones: como el menú de contrarreloj, pero cada valor admite «aleatorio».
    /// El anfitrión la edita y los invitados la ven en directo sin poder cambiarla.
    /// </summary>
    public sealed partial class Mp
    {
        const string RandomText = "aleatorio";

        KitScreen condScreen;
        Text condInfo, condCardText;
        KitSelector condArea, condStage, condWay, condWeather, condClass, condCollisions;
        KitButton condGo, condBack;
        KitStageCard condCard;
        readonly List<int> condAreaVals = new List<int>(), condStageVals = new List<int>(),
            condWeatherVals = new List<int>(), condClassVals = new List<int>();
        bool condDirty;
        string condNavKey;

        internal bool ConditionsScreenOpen => condScreen && condScreen.IsTop;

        void BuildConditionsScreen()
        {
            if (condScreen) return;
            var s = KitScreen.Create("Multiplayer Conditions", "multijugador");
            var col = s.Column;
            condInfo = Line(col, Kit.TextKind.Info, "", 1000f, 40f);
            KitScreen.Space(col, 20f);
            condArea = KitSelector.Create(col, "país", null, 0, i => EditConditions(c => c.Area = condAreaVals[i]));
            condStage = KitSelector.Create(col, "tramo", null, 0, i => EditConditions(c => c.Scene = condStageVals[i]));
            condWay = KitSelector.Create(col, "sentido", new[] { RandomText, "normal", "inverso" }, 1,
                i => EditConditions(c => c.Way = (RaceConditions.Direction)i));
            condWeather = KitSelector.Create(col, "meteorología", null, 0, i => EditConditions(c => c.Weather = condWeatherVals[i]));
            condClass = KitSelector.Create(col, "categoría", null, 0, i => EditConditions(c => c.CarClass = condClassVals[i]));
            condCollisions = KitSelector.Create(col, "colisiones", new[] { "sí", "no" }, 0, i => EditConditions(c => c.Collisions = i == 0));
            KitScreen.Space(col, 30f);
            condGo = KitButton.Create(col, "elegir coche", HostConfirmConditions);
            condBack = KitButton.Create(col, "volver a la sala", () => condScreen.Close());

            condCard = SideStageCard(s, out condCardText);

            s.Pushed = () => { condDirty = true; condNavKey = null; };
            ConditionsChanged += () => condDirty = true;
            condScreen = s;
        }

        /// <summary>
        /// Tarjeta del tramo a la derecha de los selectores, como en la contrarreloj, con un texto en
        /// su lugar para cuando el tramo es aleatorio.
        /// </summary>
        static KitStageCard SideStageCard(KitScreen s, out Text text)
        {
            var stageCard = KitStageCard.Create(s.transform);
            var card = (RectTransform)stageCard.Root.transform;
            card.anchorMin = card.anchorMax = new Vector2(0f, 0.5f);
            card.pivot = new Vector2(0f, 1f);
            card.anchoredPosition = new Vector2(145f + 900f, 290f - 60f);
            text = Kit.Text(s.transform, Kit.TextKind.Body, "", "Tramo sorpresa");
            var ct = text.rectTransform;
            ct.anchorMin = ct.anchorMax = new Vector2(0f, 0.5f);
            ct.pivot = new Vector2(0f, 1f);
            ct.anchoredPosition = card.anchoredPosition;
            ct.sizeDelta = new Vector2(420f, 120f);
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return stageCard;
        }

        void ShowConditionsScreen()
        {
            BuildConditionsScreen();
            if (condScreen.IsTop) return;
            condDirty = true;
            RefreshConditionsScreen();
            condScreen.Push(IsHost ? condArea.gameObject : condBack.gameObject);
        }

        /// <summary>Anfitrión: aplica un cambio, corrige lo que deje de tener sentido y lo envía.</summary>
        void EditConditions(System.Action<RaceConditions> edit)
        {
            if (!IsHost) return;
            var c = Conditions.Clone();
            edit(c);
            NormalizeConditions(c);
            SetConditions(c);
            condDirty = true;
        }

        /// <summary>
        /// Deja las condiciones en valores válidos: país que tengan todos, y tramo y clima de ese
        /// país (con el país aleatorio, también lo son el tramo y el clima).
        /// </summary>
        void NormalizeConditions(RaceConditions c)
        {
            var areas = RaceConditions.AreasIn(CommonAreas());
            if (c.Area != RaceConditions.Random && !areas.Contains(c.Area))
                c.Area = areas.Count > 0 ? areas[0] : RaceConditions.Random;
            if (c.StageForcedRandom) { c.Scene = RaceConditions.Random; c.Weather = RaceConditions.Random; return; }
            if (c.Scene != RaceConditions.Random && RaceConditions.FindStage(c.Area, c.Scene, true) == null) c.Scene = RaceConditions.Random;
            if (c.Weather != RaceConditions.Random && !RaceConditions.WeathersOf(c.Area).Contains((ConditionTypes.Weather)c.Weather))
                c.Weather = RaceConditions.Random;
        }

        float nextCondRefresh;

        void TickConditionsScreen()
        {
            if (!condScreen || !condScreen.InStack) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextCondRefresh && !condDirty) return;
            nextCondRefresh = now + 0.25f;
            // El anfitrión vigila que un piloto nuevo sin algún DLC no deje un país imposible.
            if (IsHost)
            {
                var c = Conditions.Clone();
                NormalizeConditions(c);
                if (!c.SameAs(Conditions)) { SetConditions(c); condDirty = true; }
            }
            RefreshConditionsScreen();
        }

        void RefreshConditionsScreen()
        {
            bool host = IsHost;
            if (host)
            {
                condGo.SetEnabled(Members().Count >= 2);
                condInfo.text = Members().Count >= 2 ? "Los demás ven tus cambios al momento." : "Hacen falta al menos 2 pilotos.";
            }
            else condInfo.text = GuestHostChoosing ? Trim(NameOf(Owner), 24) + " está eligiendo las condiciones…"
                : Plan != null ? "Condiciones elegidas. ¡Elige coche!" : "Condiciones de la última carrera.";
            condGo.gameObject.SetActive(host);
            // Con el país aleatorio, tramo y clima también lo son: se muestran en gris, sin poder elegirlos.
            bool forced = Conditions.StageForcedRandom;
            condStage.interactable = condWeather.interactable = !forced;
            // La navegación salta lo que no se ve o no se puede usar (p. ej. «elegir coche» para los invitados).
            string navKey = host + "|" + condGo.interactable + "|" + forced;
            if (navKey != condNavKey)
            {
                condNavKey = navKey;
                KitScreen.LinkVertical(new Selectable[] { condArea, condStage, condWay, condWeather, condClass, condCollisions, condGo, condBack });
            }
            if (!condDirty) return;
            condDirty = false;

            var c = Conditions;
            foreach (var sel in new[] { condArea, condStage, condWay, condWeather, condClass, condCollisions }) sel.ReadOnly = !host;

            // País: los que tienen todos (el invitado ve los suyos más el elegido).
            var areas = RaceConditions.AreasIn(host ? CommonAreas() : LocalAreas());
            if (c.Area != RaceConditions.Random && !areas.Contains(c.Area)) areas.Add(c.Area);
            var names = new List<string> { RandomText };
            condAreaVals.Clear(); condAreaVals.Add(RaceConditions.Random);
            foreach (var a in areas) { condAreaVals.Add(a); names.Add(AreaManager.GetAreaStringLocalized((AreaManager.Areas)a)); }
            condArea.SetOptions(names, condAreaVals.IndexOf(c.Area));

            // Tramo y clima del país elegido.
            names = new List<string> { RandomText };
            condStageVals.Clear(); condStageVals.Add(RaceConditions.Random);
            var weatherNames = new List<string> { RandomText };
            condWeatherVals.Clear(); condWeatherVals.Add(RaceConditions.Random);
            if (!c.StageForcedRandom)
            {
                foreach (var st in RaceConditions.ScenesOf(c.Area)) { condStageVals.Add(st.SceneConstant); names.Add(st.Name.ToLower()); }
                foreach (var w in RaceConditions.WeathersOf(c.Area)) { condWeatherVals.Add((int)w); weatherNames.Add(Location.GetWeatherString(w).ToLower()); }
            }
            condStage.SetOptions(names, Mathf.Max(0, condStageVals.IndexOf(c.Scene)));
            condWeather.SetOptions(weatherNames, Mathf.Max(0, condWeatherVals.IndexOf(c.Weather)));
            condWay.SetIndex((int)c.Way);

            // Categoría.
            names = new List<string> { RandomText };
            condClassVals.Clear(); condClassVals.Add(RaceConditions.Random);
            var classes = CarManager.GetClassStrings();
            for (int i = 0; i < classes.Count; i++) { condClassVals.Add(i); names.Add(classes[i]); }
            condClass.SetOptions(names, Mathf.Max(0, condClassVals.IndexOf(c.CarClass)));
            condCollisions.SetIndex(c.Collisions ? 0 : 1);

            // Tarjeta: el tramo elegido o, si es aleatorio, un aviso.
            Stage stage = null;
            if (!c.StageForcedRandom && c.Scene != RaceConditions.Random && c.Way != RaceConditions.Direction.Random)
            {
                var found = RaceConditions.FindStage(c.Area, c.Scene, c.Way == RaceConditions.Direction.Forward);
                if (found != null)
                    stage = new Stage(found) { Weather = c.Weather == RaceConditions.Random ? ConditionTypes.Weather.None : (ConditionTypes.Weather)c.Weather };
            }
            condCard.Show(stage);
            condCardText.gameObject.SetActive(stage == null);
            condCardText.text = c.StageForcedRandom ? "Tramo sorpresa: país, tramo y clima se sortean al elegir coche."
                : c.Scene == RaceConditions.Random ? "Tramo sorpresa: se sortea entre los de " + AreaManager.GetAreaStringLocalized((AreaManager.Areas)c.Area) + "."
                : "Sentido sorpresa: se sortea al elegir coche.";
        }
    }
}
