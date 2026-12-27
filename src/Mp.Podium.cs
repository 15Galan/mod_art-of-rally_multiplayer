using System.Collections.Generic;
using ArtOfRallyMultiplayer.Ui;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Podio del rally: al volver al menú tras un rally terminado, la escena del garaje con los
    /// coches de los tres primeros de la general (el campeón en el centro, delante), la
    /// clasificación a la izquierda y, bajo cada coche, su puesto con la corona de laurel de la
    /// trayectoria (el campeón, en negrita).
    /// </summary>
    public sealed partial class Mp
    {
        sealed class PodiumEntry
        {
            public RallyDriver Driver;
            public string Prefab;
            public Livery Livery;
        }

        // Plazas del podio (lateral, fondo, giro), en metros como las del garaje. El giro es respecto
        // a mirar a la cámara (positivo, hacia la izquierda de la pantalla): el primero, en el centro y
        // de frente; el segundo a la izquierda y el tercero a la derecha, algo más atrás y girados 45°
        // hacia fuera.
        static readonly Vector3[][] PodiumScenes =
        {
            new[] { new Vector3(0f, -1.2f, 0f) },
            new[] { new Vector3(-2.2f, -1.2f, 0f), new Vector3(2.4f, 0.4f, -45f) },
            new[] { new Vector3(0f, -1.6f, 0f), new Vector3(-4.0f, 0.2f, 45f), new Vector3(4.0f, 0.2f, -45f) },
        };

        RallyInfo podiumRally;               // el rally del podio (null = no hay podio pendiente)
        int podiumArea, podiumClass;
        readonly List<PodiumEntry> podium = new List<PodiumEntry>();
        bool podiumPending;                  // abrirlo al volver a la sala

        KitScreen podiumScreen;
        Text podiumHeading, podiumSub;
        readonly List<KitRow> podiumRows = new List<KitRow>();
        KitButton podiumAgain, podiumBack;
        readonly List<(RectTransform root, Text rank, Text name, Text detail)> podiumLabels = new List<(RectTransform, Text, Text, Text)>();
        Vector3[] podiumSlots = new Vector3[0];
        bool podiumFramed;
        float podiumFrameAt;                 // encuadre tras el acercamiento de la cámara del juego
        readonly HashSet<int> podiumFailed = new HashSet<int>(); // plazas cuyo coche no se pudo copiar
        bool podiumGarage;                   // la escena del garaje ya está a la vista
        int podiumGarageTries;
        float nextPodium;

        internal bool PodiumScreenOpen => podiumScreen && podiumScreen.IsTop;

        /// <summary>¿Hay podio? (un rally terminado con al menos un piloto clasificado)</summary>
        static bool HasPodium(RallyInfo info) => info != null && info.Over && info.Drivers.Exists(d => !d.Out && d.Completed > 0);

        /// <summary>
        /// Al volver al menú tras el rally: se apuntan los tres primeros con su coche y librea
        /// (después ya no estarán en el plan, y los demás pueden irse de la sala).
        /// </summary>
        void CapturePodium()
        {
            var info = Plan?.Rally;
            podium.Clear();
            podiumPending = false;
            podiumRally = null;
            if (!HasPodium(info)) return;
            podiumRally = info;
            podiumArea = Plan.Area;
            podiumClass = Plan.CarClass;
            foreach (var d in info.General())
            {
                if (podium.Count >= 3 || d.Out || d.Completed == 0) break;
                var e = new PodiumEntry { Driver = d };
                if (d.Id == Me.m_SteamID) { var car = LocalCar(); e.Prefab = car.prefab; e.Livery = car.livery; }
                else if (Peers.TryGetValue(d.Id, out var p)) { e.Prefab = p.CarPrefab; e.Livery = PeerLivery(p); }
                podium.Add(e);
            }
            podiumPending = true;
            Plugin.Log.LogInfo("Podium: " + string.Join(", ", podium.ConvertAll(e => e.Driver.Name + " (" + e.Prefab + ")")) + ".");
        }

        /// <summary>Con la sala abierta, el podio pendiente encima.</summary>
        void TickPodiumOpen()
        {
            // Invitado: el anfitrión ya prepara otra partida, a ella.
            if (!IsHost && PodiumScreenOpen && (guestShowConditions || pendingApply)) { podiumScreen.Close(); return; }
            if (!podiumPending || !RoomScreenOpen) return;
            podiumPending = false;
            ShowPodiumScreen();
        }

        void BuildPodiumScreen()
        {
            if (podiumScreen) return;
            var s = KitScreen.Create("Multiplayer Podium", "podio");
            var col = s.Column;
            const float w = 560f; // tercio izquierdo: la escena ocupa el resto
            podiumHeading = Line(col, Kit.TextKind.Body, "", w, 44f);
            podiumSub = Line(col, Kit.TextKind.Info, "", w, 36f);
            KitScreen.Space(col, 20f);
            podiumRows.Clear();
            for (int i = 0; i < MaxPlayers; i++)
            {
                var row = KitRow.Create(col, false);
                row.SetWidths(50f, 230f, 0f, 150f, 130f);
                podiumRows.Add(row);
            }
            KitScreen.Space(col, 24f);
            podiumAgain = KitButton.Create(col, "otro rally", () =>
            {
                if (!IsHost || !InRoom) return;
                podiumScreen.Close();
                HostBeginRallySetup();
            });
            podiumBack = KitButton.Create(col, "volver a la sala", () => podiumScreen.Close());
            BuildPodiumLabels(s.transform);
            s.Pushed = OnPodiumPushed;
            s.Popped = OnPodiumPopped;
            podiumScreen = s;
        }

        /// <summary>
        /// Los tres primeros bajo la escena, como los pilotos del garaje: tres columnas fijas (1.º,
        /// 2.º y 3.º) con la corona y el puesto a la izquierda y, al lado, el nombre y, debajo, coche
        /// y tiempo.
        /// </summary>
        void BuildPodiumLabels(Transform screen)
        {
            podiumLabels.Clear();
            var strip = new GameObject("Podium drivers", typeof(RectTransform));
            var srt = (RectTransform)strip.transform;
            srt.SetParent(screen, false);
            // Igual que la rejilla del garaje: los dos tercios derechos, a la altura de los botones.
            srt.anchorMin = new Vector2(0.4f, 0f);
            srt.anchorMax = new Vector2(1f, 0f);
            srt.pivot = new Vector2(0.5f, 0f);
            srt.offsetMin = new Vector2(0f, 170f);
            srt.offsetMax = new Vector2(-145f, 320f);
            var g = strip.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(315f, 80f);
            g.spacing = new Vector2(30f, 14f);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 3;
            g.childAlignment = TextAnchor.UpperLeft;

            var standing = WreathTemplate();
            for (int i = 0; i < 3; i++)
            {
                var block = new GameObject("Podium " + (i + 1), typeof(RectTransform));
                var rt = (RectTransform)block.transform;
                rt.SetParent(strip.transform, false);
                var h = block.AddComponent<HorizontalLayoutGroup>();
                h.childControlWidth = h.childControlHeight = true;
                h.childForceExpandWidth = false;
                h.childForceExpandHeight = false;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.spacing = 12f;

                // La corona, con el puesto dentro.
                var badge = new GameObject("Wreath", typeof(RectTransform));
                badge.transform.SetParent(block.transform, false);
                Kit.Size(badge, 80f, 80f);
                Text rank = null;
                if (standing)
                {
                    var wreath = Kit.Clone(standing, badge.transform, "Standing");
                    Fill((RectTransform)wreath.transform);
                    var img = wreath.transform.Find("Wreath")?.GetComponent<Image>();
                    if (img)
                    {
                        Fill(img.rectTransform);
                        img.enabled = true;
                        img.preserveAspect = true;
                    }
                    rank = wreath.transform.Find("OverallStanding")?.GetComponent<Text>();
                    if (rank)
                    {
                        Fill(rank.rectTransform);
                        // El hueco de la corona queda algo por encima de su centro (abajo va el lazo).
                        rank.rectTransform.offsetMin = rank.rectTransform.offsetMax = new Vector2(0f, 5f);
                    }
                    // El botón de temporada las anima desde transparente: aquí, opacas.
                    foreach (var gr in wreath.GetComponentsInChildren<Graphic>(true)) { var c = gr.color; c.a = 1f; gr.color = c; }
                }
                if (!rank)
                {
                    rank = Kit.Text(badge.transform, Kit.TextKind.Body, "");
                    Fill(rank.rectTransform);
                }
                rank.alignment = TextAnchor.MiddleCenter;
                rank.resizeTextForBestFit = false;
                rank.fontSize = 30;
                rank.horizontalOverflow = HorizontalWrapMode.Overflow;

                var texts = new GameObject("Texts", typeof(RectTransform));
                texts.transform.SetParent(block.transform, false);
                Kit.Size(texts, 223f, 80f);
                var v = texts.AddComponent<VerticalLayoutGroup>();
                v.childControlWidth = v.childControlHeight = true;
                v.childForceExpandWidth = true;
                v.childForceExpandHeight = false;
                v.childAlignment = TextAnchor.MiddleLeft;
                var name = ColumnText(texts.transform, Kit.TextKind.Body, 36f);
                var detail = ColumnText(texts.transform, Kit.TextKind.Info, 30f);
                block.SetActive(false);
                podiumLabels.Add((rt, rank, name, detail));
            }
        }

        static void Fill(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>«Standing» (corona y puesto) de los botones de temporada de la trayectoria.</summary>
        GameObject WreathTemplate()
        {
            try
            {
                foreach (var b in panels.GetComponentsInChildren<CustomButtonSeason>(true))
                {
                    var t = b.transform.Find("Standing");
                    if (t && t.Find("Wreath")) return t.gameObject;
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Podium: " + e.Message); }
            Plugin.Log.LogWarning("Podium: wreath template not found.");
            return null;
        }

        void ShowPodiumScreen()
        {
            if (podiumRally == null || !panels || !Kit.Init(panels)) return;
            BuildPodiumScreen();
            if (podiumScreen.IsTop) return;
            podiumScreen.Push((IsHost ? podiumAgain : podiumBack).gameObject);
        }

        void OnPodiumPushed()
        {
            podiumFramed = false;
            podiumFrameAt = -1f;
            podiumFailed.Clear();
            nextPodium = 0f;
            RefreshPodiumTexts();
            podiumGarageTries = 0;
            podiumGarage = TryShowPodiumGarage();
        }

        /// <summary>
        /// La escena del garaje. Recién cargado el menú puede fallar (el garaje del juego aún no se ha
        /// preparado): se reintenta durante unos segundos.
        /// </summary>
        bool TryShowPodiumGarage()
        {
            try
            {
                var chooser = CarChooser();
                if (!chooser) return false;
                // De vuelta al menú, el juego deja el modo de juego vacío (sin datos de temporada) y el
                // garaje los necesita: los de la contrarreloj con la categoría del rally, como el garaje.
                if (GameModeManager.GetSeasonDataCurrentGameMode() == null) panels.SetTimeChaserGameMode();
                CarManager.SetChosenClass((Car.CarClass)podiumClass);
                // Y un coche elegido (la temporada nueva no tiene): el juego lo usa al pintar libreas.
                var cars = CarManager.GetCurrentCarsListForClass((Car.CarClass)podiumClass);
                if (GameModeManager.GetSeasonDataCurrentGameMode().SelectedCar == null && cars != null && cars.Count > 0)
                    CarManager.SetChosenCar(Mathf.Clamp(SaveGame.GetInt(((Car.CarClass)podiumClass).ToString()), 0, cars.Count - 1));
                chooser.InitForCarChooser();
                Plugin.Log.LogInfo("Podium: garage shown" + (podiumGarageTries > 0 ? " (try " + (podiumGarageTries + 1) + ")." : "."));
                return true;
            }
            catch (System.Exception e)
            {
                if (podiumGarageTries == 0) Plugin.Log.LogWarning("Podium: garage not ready yet: " + e);
                return false;
            }
            finally { podiumGarageTries++; }
        }

        void OnPodiumPopped()
        {
            ClearLineup();
            foreach (var l in podiumLabels) if (l.root) l.root.gameObject.SetActive(false);
            try
            {
                CarChooser()?.UnInitForCarChooser();
                if (panels) panels.MoveCameraToDefault();
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Podium: " + e.Message); }
        }

        void RefreshPodiumTexts()
        {
            var info = podiumRally;
            podiumHeading.text = "rally | " + AreaManager.GetAreaStringLocalized((AreaManager.Areas)podiumArea) + " · "
                + info.StageCount + (info.StageCount == 1 ? " tramo" : " tramos");
            var sub = new List<string>();
            var classes = CarManager.GetClassStrings();
            if (podiumClass >= 0 && podiumClass < classes.Count) sub.Add(classes[podiumClass]);
            sub.Add("daño " + DamageLevelNames()[Mathf.Clamp(info.Damage, 0, 4)]);
            podiumSub.text = string.Join("  ·  ", sub);

            // Clasificación general final.
            var general = info.General();
            long leader = general.Count > 0 && !general[0].Out ? general[0].Total : -1;
            for (int i = 0; i < podiumRows.Count; i++)
            {
                var row = podiumRows[i];
                if (i >= general.Count) { row.gameObject.SetActive(false); continue; }
                row.gameObject.SetActive(true);
                var d = general[i];
                string time, extra = null;
                if (d.Out)
                {
                    int at = d.Times.IndexOf(-1);
                    time = at >= 0 ? "abandono" : "fuera";
                    if (at >= 0) extra = "tramo " + (at + 1);
                }
                else
                {
                    time = FormatTime((int)d.Total);
                    if (i > 0 && leader >= 0) extra = "+" + FormatTime((int)(d.Total - leader));
                }
                row.Highlight = d.Id == Me.m_SteamID;
                row.Set(d.Out ? "–" : (i + 1).ToString(), Trim(d.Name, 18), "", time, extra);
            }

            podiumAgain.gameObject.SetActive(IsHost && InRoom);
            var items = new List<Selectable>();
            if (podiumAgain.gameObject.activeSelf) items.Add(podiumAgain);
            items.Add(podiumBack);
            KitScreen.LinkVertical(items);

            for (int i = 0; i < podiumLabels.Count; i++)
            {
                var l = podiumLabels[i];
                if (i >= podium.Count) continue;
                var e = podium[i];
                l.rank.text = (i + 1).ToString();
                // El campeón, con la corona más grande; el segundo y el tercero, algo menores.
                float size = i == 0 ? 80f : 64f;
                var badge = l.root.Find("Wreath");
                if (badge) Kit.Size(badge.gameObject, size, size);
                l.rank.fontSize = i == 0 ? 30 : 24;
                // Columnas en el orden de los coches: 2.º, 1.º y 3.º de izquierda a derecha.
                l.root.SetSiblingIndex(podium.Count == 3 ? (i == 0 ? 1 : i == 1 ? 0 : 2) : i);
                l.name.text = Trim(e.Driver.Name, 18);
                l.name.fontStyle = i == 0 ? FontStyle.Bold : FontStyle.Normal;
                string car = string.IsNullOrEmpty(e.Driver.Car) ? "" : e.Driver.Car + "  ·  ";
                l.detail.text = car + FormatTime((int)e.Driver.Total);
            }
        }

        /// <summary>Coloca los coches del podio, encuadra la escena y pone cada texto bajo su coche.</summary>
        void TickPodium(float now)
        {
            if (!PodiumScreenOpen || podiumRally == null || now < nextPodium) return;
            nextPodium = now + 0.1f;
            if (!podiumGarage)
            {
                if (podiumGarageTries < 50) podiumGarage = TryShowPodiumGarage();
                if (!podiumGarage) return;
            }

            var mine = DisplayedCar();
            var chooser = CarChooser();
            var target = chooser ? chooser.transform.Find("CarCameraTarget") : null;
            if (mine == null || !target) return;
            var mineGo = mine.CarGameObject;
            if (!movedDisplays.ContainsKey(mineGo)) movedDisplays[mineGo] = (mineGo.transform.position, mineGo.transform.rotation);
            var home = movedDisplays[mineGo];
            // Tu coche de escaparate no sale: en el podio van copias de los tres primeros.
            mineGo.transform.position = home.pos + Vector3.down * 100f;

            Vector3 depth = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, depth);
            Vector3 centre = LightCircleCentre(home.pos, depth);
            // De frente: el morro hacia la cámara.
            Quaternion facing = Quaternion.LookRotation(-depth, Vector3.up);
            var scene = PodiumScenes[Mathf.Clamp(podium.Count, 1, 3) - 1];
            Vector3 SlotPos(Vector3 s) => centre + lateral * s.x + depth * s.y;

            if (podiumSlots.Length != scene.Length) podiumSlots = new Vector3[scene.Length];
            for (int i = 0; i < podium.Count && i < scene.Length; i++)
            {
                var e = podium[i];
                podiumSlots[i] = SlotPos(scene[i]);
                if (string.IsNullOrEmpty(e.Prefab) || podiumFailed.Contains(i)) continue;
                ulong key = (ulong)(i + 1); // plazas del podio (no pilotos): no chocan con el garaje, que está cerrado
                string carKey = e.Prefab + "|" + RemoteCar.LiveryKeyOf(e.Livery);
                lineup.TryGetValue(key, out var car);
                if (car == null || !car.Go || car.Key != carKey)
                {
                    DestroyShowCar(car);
                    try { car = CreateShowCar(e.Prefab, e.Livery, (Car.CarClass)podiumClass); }
                    catch (System.Exception ex)
                    {
                        Plugin.Log.LogWarning("Podium: could not show the car of " + e.Driver.Name + " (" + e.Prefab + "): " + ex);
                        podiumFailed.Add(i); // no se reintenta: fallaría igual
                        car = null;
                    }
                    if (car == null) { lineup.Remove(key); continue; }
                    car.Key = carKey;
                    DimHeadlights(car.Go, false);
                    lineup[key] = car;
                }
                car.Go.transform.SetPositionAndRotation(podiumSlots[i], Quaternion.AngleAxis(scene[i].z, Vector3.up) * facing);
            }

            // Como en el garaje: se encuadra cuando el juego ha terminado de acercar su cámara.
            if (podiumFrameAt < 0f) podiumFrameAt = now + 1.2f;
            if (!podiumFramed && now >= podiumFrameAt)
            {
                podiumFramed = true;
                FrameScene(new List<Vector3>(podiumSlots), target, home.pos.y);
            }
            if (podiumFramed) PlacePodiumLabels();
        }

        /// <summary>Los bloques de los tres primeros (columnas fijas: no siguen a los coches).</summary>
        void PlacePodiumLabels()
        {
            for (int i = 0; i < podiumLabels.Count; i++)
                podiumLabels[i].root.gameObject.SetActive(i < podium.Count);
        }
    }
}
