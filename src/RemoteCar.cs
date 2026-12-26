using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>Marca los objetos de coches remotos y dice de quién son.</summary>
    internal sealed class RemoteCarTag : MonoBehaviour
    {
        public ulong Owner;
    }

    /// <summary>
    /// Coche de otro piloto: el prefab real del juego sin scripts ni audio, con un
    /// Rigidbody cinemático que sigue las posiciones recibidas (interpoladas).
    /// Con colisiones activas, el coche local choca contra él de forma física.
    /// </summary>
    internal sealed class RemoteCar
    {
        const float InterpDelay = 0.12f;    // retardo de interpolación (s)
        const float MaxExtrapolation = 0.3f;
        const float TeleportDistance = 12f;

        public GameObject Root;
        Rigidbody body;
        readonly List<Collider> colliders = new List<Collider>();
        readonly List<(Transform t, float maxSteer, float radius)> wheels = new List<(Transform, float, float)>();
        float wheelAngle;
        bool collisionsWanted;
        Transform headlightAt;
        // Luces de freno: copias propias del material de los pilotos (el del prefab lo comparten
        // todos los coches de ese modelo, también el tuyo) y las dos luces que alumbran detrás.
        readonly List<Material> brakeMaterials = new List<Material>();
        Color brakeBase;
        Transform brakeLeftAt, brakeRightAt;
        Light[] brakeLights = new Light[0];
        bool braking, brakeNight;
        int brakeShown = -1;
        float ghostUntil;
        Vector3 targetPos;
        Quaternion targetRot = Quaternion.identity;
        float steer, wheelSpeed;
        bool hasTarget;
        public string Prefab { get; private set; }

        static readonly int MainTex = Shader.PropertyToID("_MainTex");
        static readonly int Dirtyness = Shader.PropertyToID("_Dirtyness");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public static RemoteCar Create(string prefabName, Livery livery, Vector3 pos, Quaternion rot, bool collisions)
        {
            if (string.IsNullOrEmpty(prefabName)) return null;
            var prefab = Resources.Load<GameObject>("Prefabs/Cars/" + prefabName + "/" + prefabName);
            if (prefab == null)
            {
                Plugin.Log.LogWarning("Car not found: " + prefabName + "; using a generic one.");
                prefabName = "Car_Mini";
                prefab = Resources.Load<GameObject>("Prefabs/Cars/Car_Mini/Car_Mini");
                livery = null;
                if (prefab == null) return null;
            }

            // Se instancia dentro de un padre inactivo para que no se ejecute ningún Awake/OnEnable del juego.
            var holder = new GameObject("MP holder");
            holder.SetActive(false);
            var go = Object.Instantiate(prefab, pos, rot, holder.transform);
            go.name = "Remote " + prefabName;
            var rc = new RemoteCar { Root = go, Prefab = prefabName };
            rc.Strip();
            rc.ApplyLivery(prefabName, livery);
            go.AddComponent<RemoteCarTag>();
            go.transform.SetParent(null, true);
            Object.Destroy(holder);

            rc.body = go.GetComponent<Rigidbody>() ?? go.AddComponent<Rigidbody>();
            rc.body.isKinematic = true;
            rc.body.useGravity = false;
            rc.body.interpolation = RigidbodyInterpolation.Interpolate;
            rc.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rc.SetCollisions(collisions);
            rc.AddHeadlight();
            rc.AddBrakeLights();
            rc.targetPos = pos;
            rc.targetRot = rot;
            return rc;
        }

        /// <summary>
        /// Faros que iluminan, como los del coche local (HeadlightManager.Init): de noche, con lluvia
        /// o con niebla, con las mismas intensidades.
        /// </summary>
        static void SetVolumetric(Behaviour v, float intensity)
        {
            if (!v) return;
            var t = v.GetType();
            var f = t.GetField("Intensity");
            if (f != null) { f.SetValue(v, intensity); return; }
            t.GetProperty("Intensity")?.SetValue(v, intensity);
        }

        void AddHeadlight()
        {
            try
            {
                var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
                if (stage == null || !headlightAt) return;
                var weather = stage.Weather;
                bool on = weather == ConditionTypes.Weather.Night || weather == ConditionTypes.Weather.Rain || weather == ConditionTypes.Weather.Fog;
                if (!on) return;
                var light = CarEffectPrefabSpawner.InstantiateLight("HeadLightStock", headlightAt);
                if (!light) return;
                // El haz volumétrico (HxVolumetricLight está en un ensamblado que el mod no referencia).
                var volumetric = light.GetComponent("HxVolumetricLight") as Behaviour;
                light.enabled = true;
                if (volumetric) volumetric.enabled = true;
                if (stage.Area == AreaManager.Areas.NORWAY) light.intensity = 2.2f;
                if (weather == ConditionTypes.Weather.Rain) { light.intensity = 1.7f; SetVolumetric(volumetric, 0.09f); }
                if (weather == ConditionTypes.Weather.Fog) { light.intensity = 0.4f; SetVolumetric(volumetric, 0.09f); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Remote car headlights: " + e.Message); }
        }

        /// <summary>
        /// Cada coche remoto usa su propia copia del material de los pilotos traseros, para encenderlos
        /// sin que se enciendan los de los demás coches del mismo modelo.
        /// </summary>
        void CopyBrakeMaterials()
        {
            foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i] || !mats[i].name.Contains("BrakeLightEmissive") || !mats[i].HasProperty(EmissionColor)) continue;
                    if (brakeMaterials.Count == 0) brakeBase = mats[i].GetColor(EmissionColor);
                    mats[i] = new Material(mats[i]);
                    brakeMaterials.Add(mats[i]);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>Las dos luces de freno del juego (BrakeEffects.InitBrakeLights), apagadas al principio.</summary>
        void AddBrakeLights()
        {
            try
            {
                var stage = GameModeManager.GetRallyDataCurrentGameMode()?.GetCurrentStage();
                brakeNight = stage != null && stage.Weather == ConditionTypes.Weather.Night;
                if (brakeLeftAt && brakeRightAt)
                    brakeLights = new[]
                    {
                        CarEffectPrefabSpawner.InstantiateLight("BrakeLight", brakeLeftAt),
                        CarEffectPrefabSpawner.InstantiateLight("BrakeLight", brakeRightAt),
                    };
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Remote car brake lights: " + e.Message); }
            ShowBrake();
        }

        /// <summary>Enciende o apaga las luces de freno con las mismas intensidades que el juego.</summary>
        void ShowBrake()
        {
            int state = braking ? 1 : 0;
            if (state == brakeShown) return;
            brakeShown = state;
            float red = braking ? (brakeNight ? 8.5f : 1.5f) : 0.9f;
            var c = new Color(red, brakeBase.g, brakeBase.b, brakeBase.a);
            foreach (var m in brakeMaterials) if (m) m.SetColor(EmissionColor, c);
            foreach (var l in brakeLights) if (l) l.intensity = braking ? 1f : 0.3f;
        }

        void Strip()
        {
            // Dónde van los faros (lo usa un script del coche que se quita a continuación).
            headlightAt = Root.GetComponentInChildren<HeadlightManager>(true)?.HeadlightPosition;
            var brakeFx = Root.GetComponentInChildren<BrakeEffects>(true);
            if (brakeFx) { brakeLeftAt = brakeFx.LeftBrakeLightTransform; brakeRightAt = brakeFx.RightBrakeLightTransform; }
            CopyBrakeMaterials();

            // Datos de las ruedas para animarlas. El modelo de cada rueda está en «model»:
            // «modelTransform» lo rellena la rueda al arrancar, y aquí no se llega a ejecutar.
            foreach (var w in Root.GetComponentsInChildren<Wheel>(true))
            {
                var model = w.model ? w.model.transform : w.modelTransform;
                if (model) wheels.Add((model, w.maxSteeringAngle, Mathf.Max(0.2f, w.radius)));
            }
            if (wheels.Count == 0) Plugin.Log.LogWarning("Remote car " + Prefab + ": no wheel models to animate.");

            // Fuera scripts del juego (varias pasadas por dependencias RequireComponent).
            for (int pass = 0; pass < 4; pass++)
            {
                bool any = false;
                foreach (var mb in Root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    any = true;
                    Object.DestroyImmediate(mb);
                }
                if (!any) break;
            }
            foreach (var a in Root.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(a);
            foreach (var ps in Root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var em = ps.emission; em.enabled = false;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            foreach (var j in Root.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
            // Solo el Rigidbody raíz.
            foreach (var rb in Root.GetComponentsInChildren<Rigidbody>(true))
                if (rb.gameObject != Root) Object.DestroyImmediate(rb);

            // Etiqueta y capa neutras: que no active puertas de cronometraje, lavados, agua, etc.
            int layer = 0; // Default
            foreach (var t in Root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.tag = "Untagged";
                t.gameObject.layer = layer;
            }

            colliders.Clear();
            foreach (var c in Root.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger) { Object.DestroyImmediate(c); continue; }
                colliders.Add(c);
            }

            // Las ruedas del prefab suelen quedar algo altas sin la suspensión.
            var wheelsRoot = Root.transform.Find("Wheels");
            if (wheelsRoot)
                for (int i = 0; i < wheelsRoot.childCount; i++)
                    wheelsRoot.GetChild(i).localPosition += Vector3.down * 0.1f;
        }

        /// <summary>
        /// Pinta la carrocería con la librea del piloto. Se usa un MaterialPropertyBlock por
        /// renderer: tiene prioridad sobre el material (que el juego comparte y modifica para el
        /// coche local) y se puede volver a aplicar si la librea llega o cambia más tarde.
        /// </summary>
        public void ApplyLivery(string prefabName, Livery livery)
        {
            if (!Root) return;
            Texture tex = null;
            string source;
            try
            {
                if (livery != null) tex = livery.LoadLiveryTexture(prefabName);
                source = livery == null ? "sin datos" : livery.Type + " '" + livery.Name + "'";
            }
            catch (System.Exception e) { source = "error: " + e.Message; }
            if (tex == null)
            {
                try { tex = new Livery(prefabName).LoadLiveryTexture(prefabName); } catch { }
                source += " -> genérica";
            }

            int painted = 0;
            var block = new MaterialPropertyBlock();
            foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mat = r.sharedMaterial;
                if (mat == null || mat.shader == null || mat.shader.name != CarShaderName) continue;
                bool isWheel = r.gameObject.name.Length == 2 && r.gameObject.name[0] == 'w';
                r.GetPropertyBlock(block);
                if (tex != null && !isWheel) { block.SetTexture(MainTex, tex); painted++; }
                if (mat.HasProperty(Dirtyness)) block.SetFloat(Dirtyness, 0.15f);
                r.SetPropertyBlock(block);
                block.Clear();
            }
            LiveryKey = LiveryKeyOf(livery);
            Plugin.Log.LogInfo($"Remote car livery {prefabName}: {source} (texture {(tex ? tex.name : "none")}, {painted} parts).");
        }

        const string CarShaderName = "Custom/CarShader1";

        /// <summary>Identifica la librea aplicada, para volver a pintar si cambia.</summary>
        public string LiveryKey { get; private set; } = "";
        public static string LiveryKeyOf(Livery l) => l == null ? "" : l.Type + "|" + l.Name + "|" + l.TexturePath;

        /// <summary>Masa real del coche (la del prefab es genérica: el juego la carga del reglaje).</summary>
        public void SetMass(float kg)
        {
            if (body && kg > 1f && !Mathf.Approximately(body.mass, kg)) body.mass = kg;
        }

        public void SetCollisions(bool on)
        {
            collisionsWanted = on;
            RefreshColliders();
        }

        void RefreshColliders()
        {
            bool on = collisionsWanted && Time.realtimeSinceStartup >= ghostUntil;
            foreach (var c in colliders) if (c && c.enabled != on) c.enabled = on;
        }

        /// <summary>Calcula la posición objetivo a partir del búfer de instantáneas.</summary>
        public void Update(Peer peer, float now, Transform localCar)
        {
            if (!Root) return;
            var buf = peer.Buffer;
            if (buf.Count == 0) return;
            float renderTime = now - peer.ClockOffset - InterpDelay;

            Snapshot a = buf[0], b = buf[0];
            bool bracket = false;
            for (int i = buf.Count - 1; i > 0; i--)
            {
                if (buf[i - 1].Time <= renderTime && buf[i].Time >= renderTime)
                {
                    a = buf[i - 1]; b = buf[i]; bracket = true;
                    break;
                }
            }

            Vector3 pos; Quaternion rot;
            if (bracket)
            {
                float span = Mathf.Max(0.0001f, b.Time - a.Time);
                float t = Mathf.Clamp01((renderTime - a.Time) / span);
                if ((b.Position - a.Position).sqrMagnitude > TeleportDistance * TeleportDistance)
                {
                    pos = b.Position; rot = b.Rotation;
                    Ghost(1.5f);
                }
                else
                {
                    // Hermite con velocidades para un movimiento suave
                    pos = Hermite(a.Position, a.Velocity * span, b.Position, b.Velocity * span, t);
                    rot = Quaternion.Slerp(a.Rotation, b.Rotation, t);
                }
                steer = Mathf.Lerp(a.Steer, b.Steer, t);
                wheelSpeed = Mathf.Lerp(a.WheelSpeed, b.WheelSpeed, t);
                braking = t < 0.5f ? a.Brake : b.Brake;
            }
            else
            {
                var last = buf[buf.Count - 1];
                if (renderTime < buf[0].Time) { pos = buf[0].Position; rot = buf[0].Rotation; }
                else
                {
                    float dt = Mathf.Clamp(renderTime - last.Time, 0f, MaxExtrapolation);
                    pos = last.Position + last.Velocity * dt;
                    rot = last.Rotation;
                }
                steer = last.Steer;
                wheelSpeed = renderTime - last.Time > 1f ? 0f : last.WheelSpeed;
                braking = last.Brake;
            }

            if (!hasTarget || (pos - targetPos).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                body.position = pos;
                body.rotation = rot;
                Root.transform.SetPositionAndRotation(pos, rot);
                if (hasTarget) Ghost(1.5f);
            }
            targetPos = pos;
            targetRot = rot;
            hasTarget = true;

            // Evita quedar encajado si aparece encima del coche local.
            if (localCar && collisionsWanted && Time.realtimeSinceStartup >= ghostUntil
                && (localCar.position - pos).sqrMagnitude < 1.2f * 1.2f)
                Ghost(1f);
            RefreshColliders();

            ShowBrake();

            // Ruedas
            wheelAngle += wheelSpeed * Time.deltaTime;
            if (wheelAngle > 1000f || wheelAngle < -1000f) wheelAngle %= Mathf.PI * 2f;
            foreach (var w in wheels)
            {
                if (!w.t) continue;
                float spin = wheelAngle * 0.32f / w.radius;
                w.t.localRotation = Quaternion.Euler(57.29578f * spin, w.maxSteer * steer, 0f);
            }
        }

        public void FixedUpdate()
        {
            if (!Root || !hasTarget) return;
            body.MovePosition(targetPos);
            body.MoveRotation(targetRot);
        }

        void Ghost(float seconds)
        {
            ghostUntil = Mathf.Max(ghostUntil, Time.realtimeSinceStartup + seconds);
            RefreshColliders();
        }

        static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * p1 + (t3 - t2) * m1;
        }

        public Vector3 Position => Root ? Root.transform.position : targetPos;

        public void Destroy()
        {
            foreach (var m in brakeMaterials) if (m) Object.Destroy(m);
            brakeMaterials.Clear();
            if (Root) Object.Destroy(Root);
            Root = null;
        }
    }
}
