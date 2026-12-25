using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultijugador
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
            public ulong Id;
        }

        readonly Dictionary<ulong, ShowCar> lineup = new Dictionary<ulong, ShowCar>();
        string lineupFrameKey;
        float lineupFrameAt = -1f, nextLineup;
        Coroutine lineupMove;
        bool lineupLogged;

        // Plazas (lateral, fondo) en metros respecto a tu coche, vistas desde la cámara del garaje:
        // primera fila a tus lados y segunda fila detrás.
        static readonly Vector2[] Slots =
        {
            new Vector2(3.4f, 0.6f), new Vector2(-3.4f, 0.4f),
            new Vector2(0.6f, 5.6f), new Vector2(-3.6f, 5.2f), new Vector2(4.4f, 5.4f),
        };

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
        ShowCar CreateShowCar(string prefab, Livery livery)
        {
            var cls = (Car.CarClass)Plan.CarClass;
            var cars = CarManager.GetCurrentCarsListForClass(cls);
            var list = ChooserList(cls);
            if (cars == null || list == null) return null;
            int idx = cars.FindIndex(c => c.prefabName == prefab);
            if (idx < 0 || idx >= list.Count || list[idx] == null || !list[idx].CarGameObject) return null;
            var src = list[idx];

            var go = Object.Instantiate(src.CarGameObject, src.CarGameObject.transform.parent);
            go.name = "MP garaje " + prefab;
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

        /// <summary>Tu coche queda en su orientación: con esta cámara girarlo descolocaría la escena.</summary>
        void KeepDisplayedCarStill()
        {
            var d = DisplayedCar();
            if (d != null && d.CarGameObject.transform.eulerAngles != d.GetDefaultCarRotation()) d.ResetRotation();
        }

        void TickLineup(float now)
        {
            if (!GarageScreenOpen || Plan == null) { ClearLineup(); return; }
            KeepDisplayedCarStill();
            if (now < nextLineup) return;
            nextLineup = now + 0.2f;

            var mine = DisplayedCar();
            var chooser = CarChooser();
            var target = chooser ? chooser.transform.Find("CarCameraTarget") : null;
            if (mine == null || !target) return;
            var mineGo = mine.CarGameObject;
            if (!lineupLogged) { lineupLogged = true; LogGarageScene(mineGo, target); }

            // Ejes de la escena vistos desde la cámara del garaje: lateral y fondo, en el suelo.
            Vector3 depth = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, depth);
            float scale = mineGo.transform.lossyScale.x;
            Vector3 origin = mineGo.transform.position;
            Quaternion baseRot = Quaternion.Euler(mine.GetDefaultCarRotation());

            var wanted = new HashSet<ulong>();
            int slot = 0;
            foreach (var m in Members())
            {
                if (m == Me || slot >= Slots.Length) continue;
                int mySlot = slot++;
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
                    catch (System.Exception e) { Plugin.Log.LogWarning("Garaje: no se pudo mostrar el coche de " + p.Name + ": " + e.Message); car = null; }
                    if (car == null) { lineup.Remove(m.m_SteamID); continue; }
                    car.Key = key;
                    car.Id = m.m_SteamID;
                    lineup[m.m_SteamID] = car;
                }

                // Plaza fija con un pequeño desorden propio de cada piloto (siempre el mismo).
                var rng = new System.Random((int)(m.m_SteamID ^ (m.m_SteamID >> 32)));
                float jx = (float)(rng.NextDouble() - 0.5) * 0.7f, jz = (float)(rng.NextDouble() - 0.5) * 1.0f;
                float yaw = (float)(rng.NextDouble() - 0.5) * 28f;
                var s = Slots[mySlot];
                Vector3 pos = origin + (lateral * (s.x + jx) + depth * (s.y + jz)) * scale;
                car.Go.transform.SetPositionAndRotation(pos, Quaternion.AngleAxis(yaw, Vector3.up) * baseRot);
            }
            foreach (var id in new List<ulong>(lineup.Keys))
                if (!wanted.Contains(id)) { DestroyShowCar(lineup[id]); lineup.Remove(id); }

            // Cámara: se reencuadra cuando cambia el número de coches (tras el acercamiento del juego).
            string frameKey = wanted.Count.ToString();
            if (frameKey != lineupFrameKey) { lineupFrameKey = frameKey; lineupFrameAt = now + 0.6f; }
            if (lineupFrameAt > 0f && now >= lineupFrameAt)
            {
                lineupFrameAt = -1f;
                FrameLineup(mineGo, target);
            }
        }

        /// <summary>
        /// Parte del encuadre del garaje del juego: misma dirección, algo más alta y alejada y mirando
        /// hacia abajo, centrada en el grupo de coches en lugar de en el tuyo.
        /// </summary>
        void FrameLineup(GameObject mine, Transform target)
        {
            var cam = Camera.main;
            if (!cam) return;
            Vector3 minePos = mine.transform.position;
            Vector3 fwd0 = target.forward;
            Vector3 look0 = target.position + fwd0 * Mathf.Max(0.1f, Vector3.Dot(minePos - target.position, fwd0));
            float baseDist = Vector3.Distance(target.position, look0);

            Vector3 centre = minePos;
            int n = 1;
            foreach (var c in lineup.Values) if (c != null && c.Go) { centre += c.Go.transform.position; n++; }
            centre /= n;

            var e = target.rotation.eulerAngles;
            float pitch = e.x > 180f ? e.x - 360f : e.x;
            pitch = Mathf.Clamp(pitch + 14f, 25f, 55f);
            var rot = Quaternion.Euler(pitch, e.y, 0f);
            int others = n - 1;
            float dist = baseDist * (others == 0 ? 1f : others <= 2 ? 1.35f : 1.6f);
            Vector3 look = look0 + (centre - minePos);
            Vector3 pos = look - rot * Vector3.forward * dist;

            if (lineupMove != null) StopCoroutine(lineupMove);
            lineupMove = StartCoroutine(MoveCamera(cam.transform, pos, rot, 0.8f));
        }

        /// <summary>Desplaza la cámara con suavizado (en tiempo real: el menú puede ir sin escala de tiempo).</summary>
        System.Collections.IEnumerator MoveCamera(Transform cam, Vector3 pos, Quaternion rot, float seconds)
        {
            Vector3 p0 = cam.position;
            Quaternion r0 = cam.rotation;
            for (float t = 0f; t < 1f && cam && GarageScreenOpen; t += Time.unscaledDeltaTime / seconds)
            {
                float k = t * t * (3f - 2f * t);
                cam.SetPositionAndRotation(Vector3.Lerp(p0, pos, k), Quaternion.Slerp(r0, rot, k));
                yield return null;
            }
            if (cam && GarageScreenOpen) cam.SetPositionAndRotation(pos, rot);
            lineupMove = null;
        }

        /// <summary>Medidas de la escena en el registro, para afinar plazas y cámara.</summary>
        void LogGarageScene(GameObject mine, Transform target)
        {
            try
            {
                WorldBounds(mine, out Bounds b);
                var sb = new System.Text.StringBuilder("Escena del garaje: coche en " + mine.transform.position
                    + ", escala " + mine.transform.lossyScale.x + ", tamaño " + b.size
                    + "; cámara del juego en " + target.position + " mirando " + target.rotation.eulerAngles);
                var diorama = GameObject.Find("CarChooserDiorama");
                if (diorama)
                    foreach (var l in diorama.GetComponentsInChildren<Light>(true))
                        sb.Append("; luz ").Append(l.name).Append(' ').Append(l.type).Append(" en ").Append(l.transform.position)
                          .Append(" alcance ").Append(l.range).Append(" ángulo ").Append(l.spotAngle)
                          .Append(l.isActiveAndEnabled ? "" : " (apagada)");
                Plugin.Log.LogInfo(sb.ToString());
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Garaje: " + e.Message); }
        }

        static void DestroyShowCar(ShowCar c)
        {
            if (c == null) return;
            if (c.Go) Object.Destroy(c.Go);
            if (c.Mat) Object.Destroy(c.Mat);
        }

        void ClearLineup()
        {
            if (lineup.Count == 0 && lineupFrameKey == null) return;
            foreach (var c in lineup.Values) DestroyShowCar(c);
            lineup.Clear();
            lineupFrameKey = null;
            lineupFrameAt = -1f;
        }

        /// <summary>Nombre corto encima de cada coche, para saber de quién es.</summary>
        void DrawGarageTags()
        {
            var cam = Camera.main;
            if (!cam || Event.current.type != EventType.Repaint) return;
            foreach (var c in lineup.Values)
            {
                if (c == null || !c.Go || !WorldBounds(c.Go, out Bounds b)) continue;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(b.center.x, b.max.y, b.center.z));
                if (sp.z <= 0f) continue;
                var content = new GUIContent(Trim(NameOf(new Steamworks.CSteamID(c.Id)), 16));
                var size = S.Tag.CalcSize(content);
                float x = sp.x / Scale, y = (Screen.height - sp.y) / Scale;
                GUI.Label(new Rect(x - size.x / 2f, y - size.y - 8f, size.x, size.y), content, S.Tag);
            }
        }
    }
}
