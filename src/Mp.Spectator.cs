using System.Collections.Generic;
using Cinemachine;
using Steamworks;
using UnityEngine;
using UnityEngine.Playables;

namespace ArtOfRallyMultijugador
{
    /// <summary>
    /// Modo espectador: con tu carrera terminada y los resultados abiertos, las cámaras de la
    /// repetición del juego siguen en directo a quien siga en el tramo, en su modo automático
    /// (helicóptero, fijas y travelling, cambiando de plano cada pocos segundos) o solo
    /// helicóptero. Al llegar o abandonar el piloto seguido pasa al siguiente; sin nadie en el
    /// tramo, enfocan tu coche. En multijugador no hay repetición de fondo (ver NoReplayPatch).
    /// </summary>
    public sealed partial class Mp
    {
        List<CinemachineVirtualCamera> specCinematic, specHeli;
        readonly Dictionary<CinemachineVirtualCamera, int> specPriorities = new Dictionary<CinemachineVirtualCamera, int>();
        CinemachineVirtualCamera specLive;
        Transform specAnchor, specLiveTarget;
        float specSwitchAt;
        int specDropLookAtFrame = -1;
        float specFarClip = -1f, specFov = -1f;
        Camera specMain;            // cámara a la que se le restauran (no la del menú si se sale)
        bool specActive;            // las cámaras del mod están en uso (a otro piloto o a tu coche)
        CinemachineBrain specBrain;
        float specCheckAt;
        readonly HashSet<string> specIntruders = new HashSet<string>();

        /// <summary>Pilotos que se pueden seguir (en el tramo), en orden de parrilla.</summary>
        internal readonly List<CSteamID> SpecIds = new List<CSteamID>();
        internal CSteamID SpecTarget;
        internal bool SpecFollowLeader = true; // «primero»: siempre a quien va en cabeza
        const float LeaderMargin = 3f;        // metros de ventaja para cambiar de líder (evita saltos en un empate)
        /// <summary>Se está mirando a otro piloto (no a tu coche).</summary>
        internal bool Spectating;
        internal bool SpecHeliOnly;

        void TickSpectator(float now)
        {
            bool want = InMpStage && ResultsScreenOpen && LocalPhase >= Phase.Finished;
            if (!want) { if (specActive) StopSpectating(); return; }
            RefreshSpecIds();
            Transform target;
            bool others = SpecIds.Count > 0;
            if (others)
            {
                if (SpecFollowLeader) SpecTarget = LeaderWithMargin();
                else if (!SpecIds.Contains(SpecTarget)) SpecTarget = LeaderAmong(SpecIds);
                target = SpecTransform(SpecTarget);
            }
            else target = ExistingEventManager()?.playerManager?.PlayerObject?.transform;
            if (!target) return;
            if (others != Spectating)
            {
                Spectating = others;
                Plugin.Log.LogInfo(others ? "Espectador: siguiendo a " + NameOf(SpecTarget) + "." : "Espectador: nadie en el tramo, a tu coche.");
            }
            if (!specActive)
            {
                if (!FindReplayCameras()) return;
                specActive = true;
                SetSpecLive(PickSpecCamera(), target);
            }
            else if (!specLive) SetSpecLive(PickSpecCamera(), target);
            else if (target != specLiveTarget)
            {
                // Con «primero», el cambio de líder no cambia de plano: la misma cámara mira al nuevo.
                if (SpecFollowLeader && others && IsRemoteCar(specLiveTarget)) RetargetSpec(target);
                else SetSpecLive(PickSpecCamera(), target);
            }
            else if (!SpecHeliOnly && now >= specSwitchAt) SetSpecLive(PickSpecCamera(), target);
            CheckSpecLive(now);
            // Como el juego: el travelling deja de mirar al coche un fotograma después de empezar.
            if (specDropLookAtFrame >= 0 && Time.frameCount >= specDropLookAtFrame)
            {
                if (specLive) specLive.LookAt = null;
                specDropLookAtFrame = -1;
            }
        }

        /// <summary>
        /// Si otra cámara del juego (p. ej. la de meta, que enfoca tu coche) se impone a la del
        /// espectador, se sube la prioridad de la nuestra por encima y se anota en el registro.
        /// </summary>
        void CheckSpecLive(float now)
        {
            if (!specLive || now < specCheckAt) return;
            specCheckAt = now + 0.5f;
            if (!specBrain) { var sc = GameObject.Find("Stage Camera"); specBrain = sc ? sc.GetComponent<CinemachineBrain>() : null; }
            if (!specBrain || specBrain.IsBlending) return;
            var active = specBrain.ActiveVirtualCamera;
            if (active == null || ReferenceEquals(active, specLive)) return;
            if (specIntruders.Add(active.Name))
                Plugin.Log.LogWarning("Espectador: se impone la cámara " + active.Name + " (prioridad " + active.Priority + ") sobre " + specLive.name + (specLive.isActiveAndEnabled ? "" : " (apagada)") + ".");
            specLive.Priority = Mathf.Max(specLive.Priority, active.Priority + 1);
        }

        static bool IsRemoteCar(Transform t) => t && t.GetComponentInParent<RemoteCarTag>() != null;

        /// <summary>Cambia de modo de cámara (automática o helicóptero) con un plano nuevo.</summary>
        internal void SetSpecHeliOnly(bool heli)
        {
            SpecHeliOnly = heli;
            if (specActive && specLiveTarget) SetSpecLive(PickSpecCamera(), specLiveTarget);
        }

        void RefreshSpecIds()
        {
            SpecIds.Clear();
            foreach (var g in Plan.Grid)
            {
                var id = new CSteamID(g);
                if (id == Me || !Peers.TryGetValue(g, out var p)) continue;
                if (p.Phase == Phase.Racing && p.Car != null && p.Car.Root) SpecIds.Add(id);
            }
        }

        CSteamID LeaderAmong(List<CSteamID> ids)
        {
            var best = ids[0];
            foreach (var id in ids)
                if (Peers[id.m_SteamID].Progress > Peers[best.m_SteamID].Progress) best = id;
            return best;
        }

        /// <summary>El que va en cabeza, pero sin cambiar de piloto por menos de LeaderMargin metros.</summary>
        CSteamID LeaderWithMargin()
        {
            var best = LeaderAmong(SpecIds);
            if (!SpecIds.Contains(SpecTarget) || best == SpecTarget) return best;
            float gap = (Peers[best.m_SteamID].Progress - Peers[SpecTarget.m_SteamID].Progress) * Track.TotalMeters;
            return gap > LeaderMargin ? best : SpecTarget;
        }

        /// <summary>Mismo plano, otro coche: las fijas y el travelling siguen donde estaban y miran al nuevo.</summary>
        void RetargetSpec(Transform target)
        {
            if (specLive.Follow != specAnchor) specLive.Follow = target;
            if (specLive.LookAt != null || specDropLookAtFrame >= 0) specLive.LookAt = target;
            specLiveTarget = target;
            Plugin.Log.LogInfo("Espectador: nuevo líder, " + NameOf(SpecTarget) + ".");
        }

        Transform SpecTransform(CSteamID id) =>
            Peers.TryGetValue(id.m_SteamID, out var p) && p.Car != null && p.Car.Root ? p.Car.Root.transform : null;

        bool FindReplayCameras()
        {
            if (specCinematic != null && specCinematic.Count > 0 && specCinematic[0]) return true;
            specCinematic = new List<CinemachineVirtualCamera>();
            specHeli = new List<CinemachineVirtualCamera>();
            specPriorities.Clear();
            var root = GameObject.Find("ReplayCameras");
            if (!root) { Plugin.Log.LogWarning("Espectador: no están las cámaras de la repetición."); return false; }
            foreach (var cam in root.GetComponentsInChildren<CinemachineVirtualCamera>() /* como el juego: solo las encendidas */)
            {
                var type = cam.GetComponent<ReplayCameraType>();
                if (!type) continue;
                // Dentro de otra cámara (p. ej. un grupo de Cinemachine) su prioridad no cuenta: la elige el grupo.
                if (cam.ParentCamera != null) { Plugin.Log.LogInfo("Espectador: cámara " + cam.name + " dentro de " + cam.ParentCamera.Name + ", no se usa."); continue; }
                var b = type.cameraTypeBehaviour;
                if (b == ReplayCameraType.CameraTypeBehaviour.GAMEPLAY) continue; // la de persecución no entra en el automático
                if (b == ReplayCameraType.CameraTypeBehaviour.HELI) specHeli.Add(cam);
                specCinematic.Add(cam);
                specPriorities[cam] = cam.Priority;
            }
            if (!specAnchor) specAnchor = new GameObject("MP espectador (punto de cámara)").transform;
            Plugin.Log.LogInfo($"Espectador: {specCinematic.Count} cámaras ({specHeli.Count} de helicóptero).");
            return specCinematic.Count > 0;
        }

        CinemachineVirtualCamera PickSpecCamera()
        {
            var list = SpecHeliOnly && specHeli.Exists(c => c && c.isActiveAndEnabled) ? specHeli : specCinematic;
            list = list.FindAll(c => c && c.isActiveAndEnabled); // una apagada no cuenta para Cinemachine
            if (list.Count == 0) return specLive ? specLive : specCinematic[0];
            if (list.Count == 1) return list[0];
            CinemachineVirtualCamera cam;
            do cam = list[Random.Range(0, list.Count)]; while (cam == specLive);
            return cam;
        }

        /// <summary>Como ReplayCameraSwitcher.SetCameraLive, pero con el coche que se sigue.</summary>
        void SetSpecLive(CinemachineVirtualCamera cam, Transform target)
        {
            var b = cam.GetComponent<ReplayCameraType>().cameraTypeBehaviour;
            specDropLookAtFrame = -1;
            switch (b)
            {
                case ReplayCameraType.CameraTypeBehaviour.STATIC_FIXED:
                case ReplayCameraType.CameraTypeBehaviour.STATIC_PAN:
                    specAnchor.position = Track.WaypointAhead(target.position, 6);
                    cam.Follow = specAnchor;
                    cam.LookAt = target;
                    break;
                case ReplayCameraType.CameraTypeBehaviour.DOLLY:
                    specAnchor.position = Track.WaypointAhead(target.position, 6);
                    var director = cam.GetComponent<PlayableDirector>();
                    if (director) director.Play();
                    cam.Follow = specAnchor;
                    cam.LookAt = target;
                    var path = cam.transform.parent ? cam.transform.parent.GetComponentInChildren<CinemachineSmoothPath>() : null;
                    if (path) path.transform.position = specAnchor.position;
                    specDropLookAtFrame = Time.frameCount + 1;
                    break;
                default:
                    cam.Follow = target;
                    cam.LookAt = target;
                    break;
            }
            foreach (var c in specCinematic) if (c) c.Priority = c == cam ? 100 : 0; // por encima de la cámara de meta
            Plugin.Log.LogInfo("Espectador: plano " + cam.name + " (" + b + ").");
            specLive = cam;
            specCheckAt = Time.realtimeSinceStartup + 1.5f; // tras la mezcla de planos
            specLiveTarget = target;
            bool heliLike = b == ReplayCameraType.CameraTypeBehaviour.HELI;
            specSwitchAt = Time.realtimeSinceStartup + (heliLike ? Random.Range(5f, 10f) : Random.Range(4f, 5f));

            var main = Camera.main;
            if (main)
            {
                if (specFarClip < 0f || specMain != main) { specMain = main; specFarClip = main.farClipPlane; specFov = main.fieldOfView; }
                var w = (ConditionTypes.Weather)Plan.Weather;
                bool day = w == ConditionTypes.Weather.Morning || w == ConditionTypes.Weather.Afternoon || w == ConditionTypes.Weather.Sunset;
                main.farClipPlane = day ? 950f : 400f;
                main.fieldOfView = cam.m_Lens.FieldOfView;
            }
        }

        void StopSpectating()
        {
            Spectating = false;
            specActive = false;
            specDropLookAtFrame = -1;
            var player = ExistingEventManager()?.playerManager?.PlayerObject;
            foreach (var kv in specPriorities)
            {
                if (!kv.Key) continue;
                kv.Key.Priority = kv.Value;
                if (player) kv.Key.Follow = kv.Key.LookAt = player.transform;
            }
            if (specMain && specFarClip >= 0f) { specMain.farClipPlane = specFarClip; specMain.fieldOfView = specFov; }
            specMain = null;
            specFarClip = specFov = -1f;
            specLive = null;
            specLiveTarget = null;
            Plugin.Log.LogInfo("Espectador: fuera.");
        }
    }
}
