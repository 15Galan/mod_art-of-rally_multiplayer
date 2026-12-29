using System.Collections.Generic;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Va en tu coche y reparte los choques con los coches de los demás. Esos coches son copias
    /// cinemáticas (de masa infinita para la física), así que Unity resuelve el choque como contra
    /// una pared: todo el golpe es para ti. Aquí te devuelves la parte que, con las masas de los dos
    /// coches, le correspondería al otro, y se la envías (Msg.Hit) para que la aplique a su coche.
    /// <para>
    /// Cada uno ve al otro con algo de retraso, así que un mismo choque puede notarlo uno solo o los
    /// dos. Para no aplicarlo dos veces: si tú también lo has notado hace poco, el golpe que llega se
    /// ignora (ya tienes tu parte); y si aplicas uno que llega, los choques que notes con ese coche
    /// durante un momento se anulan (es el mismo choque, que llega tarde a tu juego).
    /// </para>
    /// </summary>
    internal sealed class LocalCarHits : MonoBehaviour
    {
        /// <summary>Por debajo de este impulso (N·s) no se reparte nada: roces y contactos en reposo.</summary>
        const float MinImpulse = 50f;
        /// <summary>Margen (s) en el que dos choques con el mismo coche se cuentan como uno.</summary>
        const float SameHitWindow = 0.3f;
        /// <summary>Empuje hacia arriba que se permite en un choque, en veces tu peso.</summary>
        const float MaxLiftFactor = 1.5f;
        /// <summary>Un contacto dura varios pasos de física: los de este tiempo (s) van en una línea del registro.</summary>
        const float LogInterval = 0.25f;
        /// <summary>
        /// Cambio de velocidad (m/s) que pueden darte como mucho los golpes que llegan de un mismo coche
        /// en <see cref="RemoteHitWindow"/>: un contacto largo llega en muchos golpes seguidos, y
        /// sumados te lanzaban por los aires.
        /// </summary>
        const float MaxRemoteDeltaV = 5f;
        const float RemoteHitWindow = 0.5f;

        sealed class Pending
        {
            public Vector3 Impulse, PointSum;
            public int Points;
        }

        /// <summary>Golpes del mismo tipo y con el mismo coche que irán juntos al registro.</summary>
        sealed class Tally
        {
            public string Start;    // tiempo de carrera y situación de los coches en el primero
            public float FlushAt, Sum, Max;
            public int Count;
        }

        Rigidbody body;
        readonly Dictionary<(ulong Owner, string Kind), Tally> tallies = new Dictionary<(ulong Owner, string Kind), Tally>();
        readonly List<(ulong Owner, string Kind)> flushed = new List<(ulong Owner, string Kind)>();
        readonly Dictionary<ulong, float> lastLocalHit = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, float> remoteHitUntil = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, (float Since, float DeltaV)> remoteBudget = new Dictionary<ulong, (float Since, float DeltaV)>();
        readonly Dictionary<ulong, Pending> pending = new Dictionary<ulong, Pending>();

        void Awake() => body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision c) => Share(c);
        void OnCollisionStay(Collision c) => Share(c);

        void Share(Collision c)
        {
            if (!body || body.isKinematic) return;
            var other = c.rigidbody;
            var tag = other ? other.GetComponent<RemoteCarTag>() : null;
            if (!tag) return;
            Vector3 j = c.impulse;
            if (j.magnitude < MinImpulse) { Log(tag.Owner, "too light to share", j); return; }
            // El signo de Collision.impulse no es fiable: el golpe que recibes te aleja del otro coche.
            if (Vector3.Dot(j, body.worldCenterOfMass - other.worldCenterOfMass) < 0f) j = -j;
            Vector3 point = ContactPoint(c);
            float now = Time.realtimeSinceStartup;

            // Sin cuñas: si el otro coche (que sigue su trayectoria pase lo que pase) mete el morro bajo
            // el tuyo, la física solo puede separaros hacia arriba y te lanza por los aires. Del empuje
            // hacia arriba solo queda lo justo para apoyarte en él (tu peso en este paso de física).
            float lift = Vector3.Dot(j, Vector3.up);
            float maxLift = body.mass * -Physics.gravity.y * Time.fixedDeltaTime * MaxLiftFactor;
            if (lift > maxLift)
            {
                Vector3 cut = Vector3.up * (lift - maxLift);
                body.AddForceAtPosition(-cut, point, ForceMode.Impulse);
                j -= cut;
            }
            if (j.magnitude < MinImpulse) return;

            // Ya te ha llegado este choque desde el otro juego: se anula el de aquí.
            if (remoteHitUntil.TryGetValue(tag.Owner, out float until) && now < until)
            {
                body.AddForceAtPosition(-j, point, ForceMode.Impulse);
                Log(tag.Owner, "cancelled (already received)", j);
                return;
            }

            // Choque entre dos masas: a cada coche le toca m_otro / (m_tuya + m_otro) del golpe contra
            // una pared. Te devuelves el resto y el otro recibe lo mismo que tú en sentido contrario.
            float mine = Mathf.Max(1f, body.mass), theirs = Mathf.Max(1f, other.mass);
            float kept = theirs / (mine + theirs);
            body.AddForceAtPosition(-j * (1f - kept), point, ForceMode.Impulse);
            lastLocalHit[tag.Owner] = now;

            if (!pending.TryGetValue(tag.Owner, out var p)) pending[tag.Owner] = p = new Pending();
            p.Impulse += -j * kept;
            p.PointSum += other.transform.InverseTransformPoint(point);
            p.Points++;
        }

        /// <summary>Envía una vez por fotograma lo acumulado en los pasos de física.</summary>
        void Update()
        {
            FlushLog(false);
            if (pending.Count == 0) return;
            foreach (var kv in pending)
            {
                var p = kv.Value;
                if (p.Points == 0) continue;
                Mp.I?.SendHit(kv.Key, p.Impulse, p.PointSum / p.Points);
                Log(kv.Key, "sent", p.Impulse);
            }
            pending.Clear();
        }

        /// <summary>Te llega tu parte de un choque que ha notado el otro.</summary>
        internal void ApplyRemoteHit(ulong owner, Vector3 impulse, Vector3 localPoint)
        {
            if (!body || body.isKinematic) return;
            float now = Time.realtimeSinceStartup;
            if (lastLocalHit.TryGetValue(owner, out float at) && now - at < SameHitWindow)
            {
                Log(owner, "received and ignored (also seen here)", impulse);
                return;
            }
            remoteHitUntil[owner] = now + SameHitWindow;

            // En horizontal: el golpe empuja y puede hacerte girar, pero no volcar ni levantarte.
            impulse = Vector3.ProjectOnPlane(impulse, Vector3.up);

            // Como mucho MaxRemoteDeltaV entre todos los golpes de este coche en la ventana.
            float mass = Mathf.Max(1f, body.mass);
            if (!remoteBudget.TryGetValue(owner, out var budget) || now - budget.Since > RemoteHitWindow)
                budget = (now, 0f);
            float dv = impulse.magnitude / mass, allowed = Mathf.Max(0f, MaxRemoteDeltaV - budget.DeltaV);
            if (dv > allowed)
            {
                Log(owner, "received and limited (part dropped)", impulse * (1f - allowed / dv));
                impulse *= allowed / dv;
                dv = allowed;
            }
            remoteBudget[owner] = (budget.Since, budget.DeltaV + dv);
            if (dv <= 0f) return;

            // A la altura del centro de masas: un golpe por debajo o por encima de él te haría volcar.
            Vector3 com = body.worldCenterOfMass;
            Vector3 arm = Vector3.ProjectOnPlane(transform.TransformPoint(localPoint) - com, Vector3.up);
            body.AddForceAtPosition(impulse, com + arm, ForceMode.Impulse);
            Log(owner, "received", impulse);
        }

        void OnDisable() => FlushLog(true);

        void Log(ulong owner, string kind, Vector3 impulse)
        {
            if (!tallies.TryGetValue((owner, kind), out var t))
                tallies[(owner, kind)] = t = new Tally { Start = Situation(owner), FlushAt = Time.realtimeSinceStartup + LogInterval };
            t.Sum += impulse.magnitude;
            t.Max = Mathf.Max(t.Max, impulse.magnitude);
            t.Count++;
        }

        void FlushLog(bool all)
        {
            if (tallies.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in tallies)
            {
                var t = kv.Value;
                if (!all && now < t.FlushAt) continue;
                Plugin.Log.LogInfo($"{t.Start}: hit {kv.Key.Kind}, {t.Sum:F0} N·s in {t.Count} (max {t.Max:F0}).");
                flushed.Add(kv.Key);
            }
            foreach (var k in flushed) tallies.Remove(k);
            flushed.Clear();
        }

        /// <summary>
        /// Tiempo de carrera y situación de los dos coches. El reloj arranca a la vez para todos: sirve
        /// para encontrar el mismo choque en el registro (y el vídeo) del otro.
        /// </summary>
        string Situation(ulong owner)
        {
            int ms = 0;
            try { ms = GameEntryPoint.EventManager.stageTimerManager.GetStageTimeMSInt(); } catch { }
            string text = $"[{ms / 60000}:{ms / 1000 % 60:00}.{ms % 1000:000}] ";
            var mp = Mp.I;
            if (mp == null || !mp.Peers.TryGetValue(owner, out var peer)) return text + "?";
            text += peer.Name;
            var root = peer.Car != null ? peer.Car.Root : null;
            var other = root ? root.GetComponent<Rigidbody>() : null;
            if (!other) return text;
            Vector3 d = transform.InverseTransformPoint(other.position);
            float theirs = peer.Buffer.Count > 0 ? peer.Buffer[peer.Buffer.Count - 1].Velocity.magnitude : 0f;
            return text + $" at {d.z:+0.0;-0.0} m ahead, {d.x:+0.0;-0.0} m right; {body.velocity.magnitude * 3.6f:F0} km/h vs {theirs * 3.6f:F0} km/h; "
                + $"{body.mass:F0} kg vs {other.mass:F0} kg; ping {peer.Rtt * 1000f:F0} ms";
        }

        static Vector3 ContactPoint(Collision c)
        {
            int n = c.contactCount;
            if (n == 0) return c.rigidbody ? c.rigidbody.worldCenterOfMass : Vector3.zero;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < n; i++) sum += c.GetContact(i).point;
            return sum / n;
        }
    }
}
