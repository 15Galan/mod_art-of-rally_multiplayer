using System.Collections.Generic;
using ArtOfRallyMultijugador.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultijugador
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
        KitButton garageReady, garageLaunch, garageBack;
        KitList garagePlayers;
        List<Car> garageCars = new List<Car>();
        Livery[] garageLiveries = new Livery[0];
        float nextGarageRefresh;
        string garageNavKey;

        internal bool GarageScreenOpen => garageScreen && garageScreen.IsTop;

        void BuildGarageScreen()
        {
            if (garageScreen) return;
            var s = KitScreen.Create("Multijugador Garaje", "garaje");
            var col = s.Column;
            const float w = 700f;
            garageInfo = Line(col, Kit.TextKind.Info, "", 1000f, 40f);
            KitScreen.Space(col, 20f);
            garageCar = KitSelector.Create(col, "coche", null, 0, SelectGarageCar);
            garageLivery = KitSelector.Create(col, "librea", null, 0, SelectGarageLivery);
            garageNote = Line(col, Kit.TextKind.Info, "", w, 50f);
            KitScreen.Space(col, 10f);
            garageReady = KitButton.Create(col, "listo", () => { if (!GarageReady) SetGarageReady(true); });
            garageLaunch = KitButton.Create(col, "salir ya", HostLaunch);
            garageBack = KitButton.Create(col, "volver a la sala", () => garageScreen.Close());
            KitScreen.Space(col, 30f);
            Line(col, Kit.TextKind.Header, "pilotos", w, 40f);
            garagePlayers = KitList.Create(col, "Pilotos garaje", w, MaxPlayers);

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
            catch (System.Exception e) { Plugin.Log.LogWarning("Garaje: no se pudo mostrar el coche 3D: " + e.Message); }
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
            catch (System.Exception e) { Plugin.Log.LogWarning("Garaje: " + e.Message); }
        }

        void SelectGarageCar(int index)
        {
            if (Plan == null || index < 0 || index >= garageCars.Count) return;
            var cls = (Car.CarClass)Plan.CarClass;
            SaveGame.SetInt(cls.ToString(), index);
            CarManager.SetChosenCar(index);
            try { CarChooser()?.ChangeCar(index); } catch { }
            var car = GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar;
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
            garageLaunch.gameObject.SetActive(host);
            garageLaunch.SetEnabled(GarageReady);

            CountGarage(out int ready, out int total);
            float countdown = LaunchCountdown;
            garageNote.text = !unlocked ? "No tienes este coche desbloqueado: elige otro."
                : countdown >= 0f ? "Todos listos: salida en " + Mathf.CeilToInt(countdown) + "…"
                : total >= 2 && ready == total ? "Todos listos: saliendo…"
                : GarageReady ? "Esperando a los demás: " + ready + "/" + total + " listos."
                : "Elige coche y librea y marca «listo».";

            // Pilotos: coche y estado de cada uno.
            var members = Members();
            garagePlayers.Resize(members.Count, false);
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var row = garagePlayers.Rows[i];
                row.SetWidths(0f, 300f, 230f, 150f, 0f);
                string carName, state;
                if (m == Me)
                {
                    carName = car != null ? car.name.ToLower() : null;
                    state = GarageReady ? "listo" : "eligiendo";
                }
                else if (Peers.TryGetValue(m.m_SteamID, out var p))
                {
                    bool inGarage = p.Phase == Phase.Garage && p.RaceId == Plan.RaceId;
                    carName = inGarage ? CarNameOf(p.CarPrefab) : null;
                    state = inGarage ? (p.GarageReady ? "listo" : "eligiendo") : PhaseText(p.Phase);
                }
                else { carName = null; state = "conectando…"; }
                row.Highlight = m == Me;
                row.Set(null, NameOf(m), carName, state);
            }

            var items = new List<Selectable> { garageCar, garageLivery, garageReady, garageLaunch, garageBack };
            var key = new System.Text.StringBuilder();
            foreach (var x in items) key.Append(x.gameObject.activeInHierarchy && x.IsInteractable() ? '1' : '0');
            if (key.ToString() == garageNavKey) return;
            garageNavKey = key.ToString();
            KitScreen.LinkVertical(items);
        }
    }
}
