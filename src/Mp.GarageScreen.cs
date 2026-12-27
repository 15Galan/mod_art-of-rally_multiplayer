using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Pantalla del garaje: coche y librea con el coche 3D del menú del juego, «listo» y la lista
    /// de pilotos con el coche que lleva cada uno.
    /// </summary>
    public sealed partial class Mp
    {
        KitScreen garageScreen;
        Text garageInfo, garageNote;
        KitSelector garageCar, garageLivery;
        KitCarSpecs garageSpecs;
        KitButton garageReady, garageBack;
        Text[] garageNames, garageDetails;
        List<Car> garageCars = new List<Car>();
        Livery[] garageLiveries = new Livery[0];
        float nextGarageRefresh;
        string garageNavKey;

        internal bool GarageScreenOpen => garageScreen && garageScreen.IsTop;

        void BuildGarageScreen()
        {
            if (garageScreen) return;
            var s = KitScreen.Create("Multiplayer Garage", "garaje");
            var col = s.Column;
            const float w = 560f;   // tercio izquierdo de la pantalla
            const float valueX = 470f; // valores más cerca de las etiquetas que en la contrarreloj (620)
            garageInfo = Line(col, Kit.TextKind.Info, "", 1000f, 40f);
            KitScreen.Space(col, 20f);
            garageCar = KitSelector.Create(col, "coche", null, 0, SelectGarageCar);
            garageLivery = KitSelector.Create(col, "librea", null, 0, SelectGarageLivery);
            garageCar.SetValueColumn(valueX, w);
            garageLivery.SetValueColumn(valueX, w);
            KitScreen.Space(col, 30f);
            garageSpecs = KitCarSpecs.Create(col, w, valueX);
            garageNote = Line(col, Kit.TextKind.Info, "", w, 40f);
            garageReady = KitButton.Create(col, "listo", () => { if (!GarageReady) SetGarageReady(true); });
            garageBack = KitButton.Create(col, "volver a la sala", () => garageScreen.Close());
            BuildGarageColumns(s.transform);

            s.Pushed = OnGaragePushed;
            s.Popped = OnGaragePopped;
            garageScreen = s;
        }

        /// <summary>Abre el garaje (en lugar de la pantalla de condiciones si es la que está abierta).</summary>
        void ShowGarageScreen()
        {
            BuildGarageScreen();
            if (garageScreen.IsTop) return;
            if (ConditionsScreenOpen || confirm.IsOpen)
            {
                garageScreen.Panel.FirstSelected = garageCar.gameObject;
                panels.PopThenAddPanelAddToHistory(garageScreen.Panel);
            }
            else garageScreen.Push(garageCar.gameObject);
        }

        void OnGaragePushed()
        {
            garageNavKey = null;
            nextGarageRefresh = 0f;
            GarageReady = false;
            if (Plan == null) return;
            var cls = (Car.CarClass)Plan.CarClass;
            garageCars = CarManager.GetCurrentCarsListForClass(cls) ?? new List<Car>();
            var names = new List<string>();
            foreach (var c in garageCars) names.Add(c.name.ToLower());
            int index = Mathf.Clamp(SaveGame.GetInt(cls.ToString()), 0, Mathf.Max(0, garageCars.Count - 1));
            garageCar.SetOptions(names, index);
            try { CarChooser()?.InitForCarChooser(); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Garage: could not show the 3D car: " + e.Message); }
            SelectGarageCar(index);
        }

        void OnGaragePopped()
        {
            GarageReady = false;
            ClearLineup();
            // Al cargar el tramo la escena cambia sola; solo hay que deshacer el garaje al volver atrás.
            if (RaceActive) return;
            try
            {
                CarChooser()?.UnInitForCarChooser();
                if (panels) panels.MoveCameraToDefault();
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Garage: " + e.Message); }
        }

        void SelectGarageCar(int index)
        {
            if (Plan == null || index < 0 || index >= garageCars.Count) return;
            var cls = (Car.CarClass)Plan.CarClass;
            SaveGame.SetInt(cls.ToString(), index);
            CarManager.SetChosenCar(index);
            try { CarChooser()?.ChangeCar(index); } catch { }
            var car = GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar;
            garageSpecs.Show(car);
            garageLiveries = LiveryManager.GetValidLiveries(car.prefabName) ?? new Livery[0];
            var names = new List<string>();
            foreach (var l in garageLiveries) names.Add((l.Name ?? "").ToLower());
            int li = Mathf.Clamp(car.GetSavedLiveryIndex(), 0, Mathf.Max(0, garageLiveries.Length - 1));
            garageLivery.SetOptions(names, li);
            SelectGarageLivery(li);
            nextGarageRefresh = 0f;
            SendStateNow(); // los demás ven el coche al momento
        }

        void SelectGarageLivery(int index)
        {
            if (index < 0 || index >= garageLiveries.Length) return;
            var car = GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar;
            var livery = garageLiveries[index];
            car.SaveLiveryIndex(index);
            CarManager.SetChosenLivery(livery);
            try
            {
                var tex = livery.LoadLiveryTexture();
                if (tex) CarChooser()?.ChangeLivery(tex);
            }
            catch { }
            SendStateNow();
        }

        /// <summary>
        /// Los demás pilotos bajo la escena, a la altura de los botones: una rejilla de 3 columnas de
        /// ancho fijo (2 filas como mucho) con el nombre y, debajo, coche y estado.
        /// </summary>
        void BuildGarageColumns(Transform screen)
        {
            var strip = new GameObject("Garage drivers", typeof(RectTransform));
            var rt = (RectTransform)strip.transform;
            rt.SetParent(screen, false);
            // Dos tercios derechos (desde el 40 % del ancho, donde empieza la escena).
            rt.anchorMin = new Vector2(0.4f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(0f, 170f);
            rt.offsetMax = new Vector2(-145f, 320f);
            var g = strip.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(315f, 66f);
            g.spacing = new Vector2(30f, 14f);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 3;
            g.childAlignment = TextAnchor.UpperLeft;
            garageNames = new Text[MaxPlayers - 1];
            garageDetails = new Text[MaxPlayers - 1];
            for (int i = 0; i < garageNames.Length; i++)
            {
                var col = new GameObject("Driver " + (i + 1), typeof(RectTransform));
                col.transform.SetParent(strip.transform, false);
                var v = col.AddComponent<VerticalLayoutGroup>();
                v.childControlWidth = v.childControlHeight = true;
                v.childForceExpandWidth = true;
                v.childForceExpandHeight = false;
                v.childAlignment = TextAnchor.UpperLeft;
                garageNames[i] = ColumnText(col.transform, Kit.TextKind.Body, 36f);
                garageDetails[i] = ColumnText(col.transform, Kit.TextKind.Info, 30f);
            }
        }

        static Text ColumnText(Transform parent, Kit.TextKind kind, float height)
        {
            var t = Kit.Text(parent, kind, "");
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            Kit.Size(t.gameObject, -1f, height);
            return t;
        }

        void UpdateGarageColumns()
        {
            // Solo los demás (lo tuyo ya está en tus selectores), en el orden de la sala, como sus plazas.
            var others = Members();
            others.RemoveAll(m => m == Me);

            for (int c = 0; c < garageNames.Length; c++)
            {
                var name = garageNames[c];
                var detail = garageDetails[c];
                if (c >= others.Count) { name.text = detail.text = ""; continue; }
                var m = others[c];
                string carName, state;
                if (Peers.TryGetValue(m.m_SteamID, out var p))
                {
                    bool inGarage = p.Phase == Phase.Garage && p.RaceId == Plan.RaceId;
                    carName = inGarage ? CarNameOf(p.CarPrefab) : null;
                    state = inGarage ? (p.GarageReady ? "listo" : "eligiendo") : PhaseText(p.Phase);
                }
                else { carName = null; state = "conectando…"; }

                const float width = 315f; // ancho fijo de la columna
                name.text = KitRow.Fit(name, NameOf(m), width);
                string line = KitRow.Fit(detail, string.IsNullOrEmpty(carName) ? state : carName + "  ·  " + state, width);
                // «listo» en naranja, como lo seleccionado.
                bool ready = state == "listo" && line.EndsWith(state);
                detail.supportRichText = true;
                detail.text = ready
                    ? line.Substring(0, line.Length - state.Length) + "<color=#" + ColorUtility.ToHtmlStringRGB(Kit.Selected) + ">" + state + "</color>"
                    : line;
            }
        }

        /// <summary>Nombre del coche de un prefab de la categoría de la carrera.</summary>
        string CarNameOf(string prefab)
        {
            if (string.IsNullOrEmpty(prefab)) return null;
            foreach (var c in garageCars) if (c.prefabName == prefab) return c.name.ToLower();
            return null;
        }

        /// <summary>«país | tramo · clima · categoría», ocultando lo que salió del sorteo.</summary>
        string PlanSummary(RacePlan p)
        {
            var parts = new List<string>();
            if (p.Rally != null)
            {
                // Rally: el país y cuántos tramos (cada uno se ve en las estampas al cargar).
                parts.Add("rally | " + AreaManager.GetAreaStringLocalized((AreaManager.Areas)p.Area) + " · " + p.Rally.StageCount
                    + (p.Rally.StageCount == 1 ? " tramo" : " tramos"));
                var cls = CarManager.GetClassStrings();
                if (p.CarClass >= 0 && p.CarClass < cls.Count) parts.Add(cls[p.CarClass]);
                if (!p.Collisions) parts.Add("sin colisiones");
                parts.Add("daño " + DamageLevelNames()[Mathf.Clamp(p.Rally.Damage, 0, 4)]);
                return string.Join("  ·  ", parts);
            }
            parts.Add((p.Secret & RacePlan.SecretStage) != 0 ? "tramo sorpresa"
                : AreaManager.GetAreaStringLocalized((AreaManager.Areas)p.Area) + " | " + p.StageName.ToLower());
            if ((p.Secret & RacePlan.SecretWeather) == 0) parts.Add(Location.GetWeatherString((ConditionTypes.Weather)p.Weather).ToLower());
            var classes = CarManager.GetClassStrings();
            if (p.CarClass >= 0 && p.CarClass < classes.Count) parts.Add(classes[p.CarClass]);
            if (!p.Collisions) parts.Add("sin colisiones");
            return string.Join("  ·  ", parts);
        }

        void TickGarageScreen(float now)
        {
            if (!garageScreen || !garageScreen.InStack || Plan == null) return;
            if (now < nextGarageRefresh) return;
            nextGarageRefresh = now + 0.2f;
            bool host = IsHost;
            var car = GameModeManager.GetSeasonDataCurrentGameMode()?.SelectedCar;
            bool unlocked = car == null || car.carStats == null || car.carStats.IsUnlocked;
            if (!unlocked && GarageReady) SetGarageReady(false);

            garageInfo.text = PlanSummary(Plan);
            garageCar.ReadOnly = garageLivery.ReadOnly = GarageReady;
            // «listo» es definitivo: el garaje dura unos segundos y se sale en cuanto lo están todos.
            garageReady.SetEnabled(unlocked && !GarageReady);

            CountGarage(out int ready, out int total);
            float countdown = LaunchCountdown;
            garageNote.text = !unlocked ? "No tienes este coche desbloqueado: elige otro."
                : total > 0 && ready == total ? "Todos listos: saliendo…"
                : countdown >= 0f ? "Empieza en " + Mathf.CeilToInt(countdown) + " s  ·  " + ready + "/" + total + " listos"
                : "Elige coche y librea antes de comenzar.";

            UpdateGarageColumns();

            var items = new List<Selectable> { garageCar, garageLivery, garageReady, garageBack };
            var key = new System.Text.StringBuilder();
            foreach (var x in items) key.Append(x.gameObject.activeInHierarchy && x.interactable ? '1' : '0');
            if (key.ToString() == garageNavKey) return;
            garageNavKey = key.ToString();
            KitScreen.LinkVertical(items);
        }
    }
}
