using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Garaje en 3D: los coches de los demás aparcados alrededor del tuyo, dentro de la escena del
    /// garaje del juego. Se usan copias de los coches de escaparate del propio menú (con su foco y su
    /// sombra preparados para esa escena), pintadas con la librea de cada piloto. Las plazas son fijas
    /// (no dependen del modelo) y cada coche va un poco torcido, como en un parque antes del rally.
    /// </summary>
    public sealed partial class Mp
    {
        sealed class ShowCar
        {
            public GameObject Go;
            public Material Mat;
            public string Key;
        }

        readonly Dictionary<ulong, ShowCar> lineup = new Dictionary<ulong, ShowCar>();
        string lineupFrameKey;
        float lineupFrameAt = -1f, nextLineup;
        Coroutine lineupMove;
        bool lineupLogged;

        // Escenas fijas según el número de coches (2 a 6), centradas en el círculo de luz del garaje.
        // Cada plaza es (lateral, fondo, giro): metros respecto al centro del círculo vistos desde la
        // cámara del juego (fondo positivo = más lejos) y grados de giro sobre la orientación del
        // escaparate. La primera plaza es la tuya; las demás, en el orden de la sala.
        static readonly Vector3[][] Scenes =
        {
            new[] { new Vector3(-2.8f, -1.2f, 0f), new Vector3(3.0f, 0.4f, -10f) },
            new[] { new Vector3(0f, -2.2f, 0f), new Vector3(-5.6f, 0.6f, 10f), new Vector3(5.6f, 0.9f, -12f) },
            new[] { new Vector3(-2.9f, -2.6f, 0f), new Vector3(3.0f, -2.2f, -7f), new Vector3(-3.2f, 3.6f, 9f), new Vector3(3.5f, 3.9f, -11f) },
            new[] { new Vector3(0f, -2.9f, 0f), new Vector3(-5.8f, -2.3f, 7f), new Vector3(5.8f, -2.0f, -9f), new Vector3(-2.9f, 3.7f, 11f), new Vector3(3.2f, 4.0f, -6f) },
            new[] { new Vector3(0f, -3.0f, 0f), new Vector3(-6.0f, -2.5f, 7f), new Vector3(6.0f, -2.2f, -9f), new Vector3(-5.8f, 3.8f, -6f), new Vector3(0.2f, 4.3f, 12f), new Vector3(6.1f, 3.9f, -10f) },
        };

        /// <summary>Inclinación de la cámara (grados hacia abajo): baja, casi como la del garaje del juego.</summary>
        const float ScenePitch = 12f;

        // Tus coches de escaparate movidos o con los faros apagados, para dejarlos como estaban.
        readonly Dictionary<GameObject, (Vector3 pos, Quaternion rot)> movedDisplays = new Dictionary<GameObject, (Vector3, Quaternion)>();
        readonly List<Light> dimmedLights = new List<Light>();

        static readonly int MainTex = Shader.PropertyToID("_MainTex");

        List<CarMenuDisplay> ChooserList(Car.CarClass cls)
        {
            var c = CarChooser();
            if (!c) return null;
            switch (cls)
            {
                case Car.CarClass.GROUP_2: return c.Sixties_Cars;
                case Car.CarClass.GROUP_3: return c.Seventies_Cars;
                case Car.CarClass.GROUP_4: return c.Eighties_Cars;
                case Car.CarClass.GROUP_B: return c.GroupB_Cars;
                case Car.CarClass.GROUP_S: return c.GroupS_Cars;
                case Car.CarClass.GROUP_A: return c.GroupA_Cars;
                case Car.CarClass.BONUS_VANS: return c.Bonus_Vans;
                case Car.CarClass.BONUS_PIAGGIO: return c.Bonus_Piaggios;
                case Car.CarClass.BONUS_DAKAR: return c.Bonus_Dakars;
                case Car.CarClass.BONUS_LOGGING: return c.Bonus_Logging;
            }
            return null;
        }

        /// <summary>Tu coche de escaparate (el que muestra el menú).</summary>
        CarMenuDisplay DisplayedCar()
        {
            var chooser = CarChooser();
            if (!chooser || chooser.AllCars == null) return null;
            foreach (var d in chooser.AllCars)
                if (d != null && d.isSelected && d.CarGameObject && d.CarGameObject.activeInHierarchy) return d;
            return null;
        }

        static bool WorldBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Copia del coche de escaparate de un modelo, con material propio y la librea dada.</summary>
        ShowCar CreateShowCar(string prefab, Livery livery, Car.CarClass? carClass = null)
        {
            var cls = carClass ?? (Car.CarClass)Plan.CarClass;
            var cars = CarManager.GetCurrentCarsListForClass(cls);
            var list = ChooserList(cls);
            if (cars == null || list == null) return null;
            int idx = cars.FindIndex(c => c.prefabName == prefab);
            if (idx < 0 || idx >= list.Count || list[idx] == null || !list[idx].CarGameObject) return null;
            var src = list[idx];

            var go = Object.Instantiate(src.CarGameObject, src.CarGameObject.transform.parent);
            go.name = "MP garage " + prefab;
            go.SetActive(true);
            var show = new ShowCar { Go = go };
            // Material propio: el del escaparate es compartido (repintarlo cambiaría tu coche).
            if (src.CarMaterial)
            {
                show.Mat = new Material(src.CarMaterial);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] == src.CarMaterial) { mats[i] = show.Mat; changed = true; }
                    if (changed) r.sharedMaterials = mats;
                }
                Texture tex = null;
                try { tex = livery?.LoadLiveryTexture(); } catch { }
                if (!tex)
                {
                    var valid = LiveryManager.GetValidLiveries(prefab, true);
                    if (valid != null && valid.Length > 0) try { tex = valid[0].LoadLiveryTexture(); } catch { }
                }
                if (tex) show.Mat.SetTexture(MainTex, tex);
            }
            return show;
        }

        void TickLineup(float now)
        {
            if (PodiumScreenOpen) return; // el podio usa la misma escena
            if (!GarageScreenOpen || Plan == null) { ClearLineup(); return; }
            if (now < nextLineup) return;
            nextLineup = now + 0.2f;

            var mine = DisplayedCar();
            var chooser = CarChooser();
            var target = chooser ? chooser.transform.Find("CarCameraTarget") : null;
            if (mine == null || !target) return;
            var mineGo = mine.CarGameObject;
            if (!movedDisplays.ContainsKey(mineGo)) movedDisplays[mineGo] = (mineGo.transform.position, mineGo.transform.rotation);
            var home = movedDisplays[mineGo];
            if (!lineupLogged) { lineupLogged = true; LogGarageScene(mineGo, target); }

            // Ejes de la escena vistos desde la cámara del garaje (lateral y fondo, en el suelo) y
            // centro del círculo de luz.
            Vector3 depth = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, depth);
            Vector3 centre = LightCircleCentre(home.pos, depth);
            Quaternion baseRot = Quaternion.Euler(mine.GetDefaultCarRotation());

            var members = Members();
            var scene = Scenes[Mathf.Clamp(members.Count, 2, 6) - 2];
            Vector3 SlotPos(Vector3 s) => centre + lateral * s.x + depth * s.y;
            Quaternion SlotRot(Vector3 s) => Quaternion.AngleAxis(s.z, Vector3.up) * baseRot;

            // Tu coche, en su plaza y con los faros sin luz.
            mineGo.transform.SetPositionAndRotation(SlotPos(scene[0]), SlotRot(scene[0]));
            DimHeadlights(mineGo, true);

            var wanted = new HashSet<ulong>();
            int slot = 1;
            foreach (var m in members)
            {
                if (m == Me || slot >= scene.Length) continue;
                var s = scene[slot++];
                if (!Peers.TryGetValue(m.m_SteamID, out var p)) continue;
                if (p.Phase != Phase.Garage || p.RaceId != Plan.RaceId || string.IsNullOrEmpty(p.CarPrefab)) continue;
                wanted.Add(m.m_SteamID);

                var livery = PeerLivery(p);
                string key = p.CarPrefab + "|" + RemoteCar.LiveryKeyOf(livery);
                lineup.TryGetValue(m.m_SteamID, out var car);
                if (car == null || !car.Go || car.Key != key)
                {
                    DestroyShowCar(car);
                    try { car = CreateShowCar(p.CarPrefab, livery); }
                    catch (System.Exception e) { Plugin.Log.LogWarning("Garage: could not show the car of " + p.Name + ": " + e.Message); car = null; }
                    if (car == null) { lineup.Remove(m.m_SteamID); continue; }
                    car.Key = key;
                    DimHeadlights(car.Go, false);
                    lineup[m.m_SteamID] = car;
                }
                car.Go.transform.SetPositionAndRotation(SlotPos(s), SlotRot(s));
            }
            foreach (var id in new List<ulong>(lineup.Keys))
                if (!wanted.Contains(id)) { DestroyShowCar(lineup[id]); lineup.Remove(id); }

            // Cámara: se encuadra la escena cuando cambia el número de plazas (tras el acercamiento
            // del juego, que también cambia el campo de visión).
            string frameKey = scene.Length.ToString();
            if (frameKey != lineupFrameKey) { lineupFrameKey = frameKey; lineupFrameAt = now + 1.1f; }
            if (lineupFrameAt > 0f && now >= lineupFrameAt)
            {
                lineupFrameAt = -1f;
                var points = new List<Vector3>();
                foreach (var s in scene) points.Add(SlotPos(s));
                FrameScene(points, target, home.pos.y);
            }
        }

        /// <summary>
        /// Centro del círculo de luz: bajo los focos de la escena (en el tema claro están apagados,
        /// pero siguen ahí). Si no se encuentran, unos metros detrás de la posición del escaparate.
        /// </summary>
        static Vector3 LightCircleCentre(Vector3 carHome, Vector3 depth)
        {
            var diorama = GameObject.Find("CarChooserDiorama");
            Vector3 sum = Vector3.zero;
            int n = 0;
            if (diorama)
                foreach (var l in diorama.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Spot) { sum += l.transform.position; n++; }
            if (n == 0) return carHome + depth * 4.7f;
            var c = sum / n;
            return new Vector3(c.x, carHome.y, c.z);
        }

        /// <summary>Faros encendidos pero sin luz: con varios coches de noche, la escena se quemaba.</summary>
        void DimHeadlights(GameObject car, bool remember)
        {
            foreach (var l in car.GetComponentsInChildren<Light>(true))
            {
                if (!l.enabled) continue;
                l.enabled = false;
                if (remember) dimmedLights.Add(l);
            }
        }

        /// <summary>
        /// Cámara baja (casi como la del garaje del juego) con la misma orientación, a la distancia
        /// justa para que la escena quepa en los dos tercios derechos de la pantalla, a la altura de
        /// los selectores.
        /// </summary>
        void FrameScene(List<Vector3> points, Transform target, float groundY)
        {
            var cam = Camera.main;
            if (!cam || points.Count == 0) return;
            var rot = Quaternion.Euler(ScenePitch, target.rotation.eulerAngles.y, 0f);
            Vector3 right = rot * Vector3.right, up = rot * Vector3.up, fwd = rot * Vector3.forward;

            Vector3 centre = Vector3.zero;
            foreach (var p in points) centre += p;
            centre /= points.Count;
            centre.y = groundY + 1f;
            float width = 0f;
            foreach (var p in points) width = Mathf.Max(width, Mathf.Abs(Vector3.Dot(p - centre, right)) * 2f);
            width += 7f; // un coche de margen

            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfW = halfH * cam.aspect;
            // La escena ocupa del 40 % al 96 % del ancho: los dos tercios derechos, sin tapar tus opciones.
            float dist = width / (0.56f * 2f * halfW);
            float visibleW = 2f * dist * halfW, visibleH = 2f * dist * halfH;
            // Mover la cámara a la izquierda y abajo lleva la escena a la derecha y arriba:
            // centro de la escena en x = 0,68 y algo por encima de la mitad de la pantalla.
            Vector3 pos = centre - fwd * dist - right * (visibleW * (0.68f - 0.5f)) - up * (visibleH * 0.06f);

            if (lineupMove != null) StopCoroutine(lineupMove);
            lineupMove = StartCoroutine(MoveCamera(cam.transform, pos, rot, 0.8f));
        }

        /// <summary>Desplaza la cámara con suavizado (en tiempo real: el menú puede ir sin escala de tiempo).</summary>
        System.Collections.IEnumerator MoveCamera(Transform cam, Vector3 pos, Quaternion rot, float seconds)
        {
            Vector3 p0 = cam.position;
            Quaternion r0 = cam.rotation;
            for (float t = 0f; t < 1f && cam && (GarageScreenOpen || PodiumScreenOpen); t += Time.unscaledDeltaTime / seconds)
            {
                float k = t * t * (3f - 2f * t);
                cam.SetPositionAndRotation(Vector3.Lerp(p0, pos, k), Quaternion.Slerp(r0, rot, k));
                yield return null;
            }
            if (cam && (GarageScreenOpen || PodiumScreenOpen)) cam.SetPositionAndRotation(pos, rot);
            lineupMove = null;
        }

        /// <summary>Medidas de la escena en el registro, para afinar plazas y cámara.</summary>
        void LogGarageScene(GameObject mine, Transform target)
        {
            try
            {
                WorldBounds(mine, out Bounds b);
                var sb = new System.Text.StringBuilder("Garage scene: car at " + mine.transform.position
                    + ", scale " + mine.transform.lossyScale.x + ", size " + b.size
                    + "; game camera at " + target.position + " looking at " + target.rotation.eulerAngles);
                var diorama = GameObject.Find("CarChooserDiorama");
                if (diorama)
                    foreach (var l in diorama.GetComponentsInChildren<Light>(true))
                        sb.Append("; light ").Append(l.name).Append(' ').Append(l.type).Append(" at ").Append(l.transform.position)
                          .Append(" range ").Append(l.range).Append(" angle ").Append(l.spotAngle)
                          .Append(l.isActiveAndEnabled ? "" : " (disabled)");
                Plugin.Log.LogInfo(sb.ToString());
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Garage: " + e.Message); }
        }

        static void DestroyShowCar(ShowCar c)
        {
            if (c == null) return;
            if (c.Go) Object.Destroy(c.Go);
            if (c.Mat) Object.Destroy(c.Mat);
        }

        void ClearLineup()
        {
            if (lineup.Count == 0 && lineupFrameKey == null && movedDisplays.Count == 0 && dimmedLights.Count == 0) return;
            foreach (var c in lineup.Values) DestroyShowCar(c);
            lineup.Clear();
            // Tus coches de escaparate vuelven a su sitio y con sus faros.
            foreach (var kv in movedDisplays) if (kv.Key) kv.Key.transform.SetPositionAndRotation(kv.Value.pos, kv.Value.rot);
            movedDisplays.Clear();
            foreach (var l in dimmedLights) if (l) l.enabled = true;
            dimmedLights.Clear();
            lineupFrameKey = null;
            lineupFrameAt = -1f;
        }
    }
}
