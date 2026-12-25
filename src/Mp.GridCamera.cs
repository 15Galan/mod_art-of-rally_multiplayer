using System.Collections.Generic;
using Cinemachine;
using Steamworks;
using UnityEngine;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// En la parrilla, la cámara del juego (la de la pantalla previa, que enfoca tu coche) enfoca al
    /// primero de la parrilla: desde atrás solo se vería el coche de delante. Se le devuelve tu
    /// coche al dar la salida.
    /// </summary>
    public sealed partial class Mp
    {
        sealed class Retargeted { public CinemachineVirtualCameraBase Cam; public Transform Follow, LookAt; }
        readonly List<Retargeted> gridCamRetargeted = new List<Retargeted>();
        CinemachineBrain gridBrain;
        Transform gridCamTarget;

        /// <summary>Coche del primero de la parrilla (null si eres tú o aún no ha llegado).</summary>
        Transform PoleCar()
        {
            if (Plan == null || Plan.Grid.Count == 0) return null;
            var id = new CSteamID(Plan.Grid[0]);
            if (id == Me) return null;
            return Peers.TryGetValue(id.m_SteamID, out var p) && p.Car != null && p.Car.Root ? p.Car.Root.transform : null;
        }

        void TickGridCamera()
        {
            var pole = PoleCar();
            var player = ExistingEventManager()?.playerManager?.PlayerObject;
            if (!pole || !player) return;
            if (!gridBrain) { var sc = GameObject.Find("Stage Camera"); gridBrain = sc ? sc.GetComponent<CinemachineBrain>() : null; }
            if (!gridBrain || !(gridBrain.ActiveVirtualCamera is CinemachineVirtualCameraBase active)) return;
            if (pole != gridCamTarget) RestoreGridCamera(); // el coche del primero se ha recreado
            gridCamTarget = pole;
            // La cámara activa y las que lleve dentro (un grupo de Cinemachine) que miren a tu coche.
            var cams = new List<CinemachineVirtualCameraBase> { active };
            cams.AddRange(active.GetComponentsInChildren<CinemachineVirtualCameraBase>());
            foreach (var cam in cams)
            {
                if (!cam || gridCamRetargeted.Exists(r => r.Cam == cam)) continue;
                bool follow = cam.Follow == player.transform, look = cam.LookAt == player.transform;
                if (!follow && !look) continue;
                gridCamRetargeted.Add(new Retargeted { Cam = cam, Follow = cam.Follow, LookAt = cam.LookAt });
                if (follow) cam.Follow = pole;
                if (look) cam.LookAt = pole;
                Plugin.Log.LogInfo("Grid: camera " + cam.Name + " now follows the pole sitter.");
            }
        }

        void RestoreGridCamera()
        {
            foreach (var r in gridCamRetargeted)
            {
                if (!r.Cam) continue;
                r.Cam.Follow = r.Follow;
                r.Cam.LookAt = r.LookAt;
            }
            gridCamRetargeted.Clear();
            gridCamTarget = null;
        }
    }
}
