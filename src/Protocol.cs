using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ArtOfRallyMultijugador
{
    /// <summary>Fase en la que está cada piloto.</summary>
    internal enum Phase : byte
    {
        Menu = 0,      // en el menú / en la sala
        Setup = 1,     // el anfitrión está eligiendo tramo
        Garage = 2,    // eligiendo coche
        Loading = 3,   // cargando el tramo
        PreStage = 4,  // en la pantalla previa del tramo
        Ready = 5,     // ha pulsado "empezar" y espera a los demás
        Racing = 6,    // en carrera
        Finished = 7,  // ha cruzado la meta
        Dnf = 8,       // abandono (daño terminal)
    }

    internal enum Msg : byte
    {
        State = 1,
        Plan = 2,
        Go = 3,
        Snap = 4,
        Finish = 5,
        Kick = 6,
        Ping = 7,
        Pong = 8,
        Setup = 9,
        Cancel = 10,
    }

    /// <summary>Configuración de una carrera, decidida por el anfitrión.</summary>
    internal sealed class RacePlan
    {
        public int RaceId;
        public int Area;
        public int Scene;
        public bool Forward;
        public string StageName = "";
        public int Weather;
        public int CarClass;
        public bool Collisions = true;
        public List<ulong> Grid = new List<ulong>();

        public void Write(BinaryWriter w)
        {
            w.Write(RaceId); w.Write(Area); w.Write(Scene); w.Write(Forward);
            w.Write(StageName ?? ""); w.Write(Weather); w.Write(CarClass); w.Write(Collisions);
            w.Write((byte)Grid.Count);
            foreach (var id in Grid) w.Write(id);
        }

        public static RacePlan Read(BinaryReader r)
        {
            var p = new RacePlan
            {
                RaceId = r.ReadInt32(), Area = r.ReadInt32(), Scene = r.ReadInt32(), Forward = r.ReadBoolean(),
                StageName = r.ReadString(), Weather = r.ReadInt32(), CarClass = r.ReadInt32(), Collisions = r.ReadBoolean(),
            };
            int n = r.ReadByte();
            for (int i = 0; i < n; i++) p.Grid.Add(r.ReadUInt64());
            return p;
        }

        public int SlotOf(ulong id) => Grid.IndexOf(id);
    }

    /// <summary>Estado del coche de un piloto en un instante.</summary>
    internal struct Snapshot
    {
        public float Time;          // reloj del emisor (segundos)
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public float Progress;      // 0..1 a lo largo del tramo
        public float WheelSpeed;    // velocidad de giro de ruedas (rad/s)
        public float Steer;         // -1..1

        public void Write(BinaryWriter w)
        {
            w.Write(Time);
            w.Write(Position.x); w.Write(Position.y); w.Write(Position.z);
            w.Write(Rotation.x); w.Write(Rotation.y); w.Write(Rotation.z); w.Write(Rotation.w);
            w.Write(Velocity.x); w.Write(Velocity.y); w.Write(Velocity.z);
            w.Write(Progress); w.Write(WheelSpeed); w.Write(Steer);
        }

        public static Snapshot Read(BinaryReader r)
        {
            var s = new Snapshot { Time = r.ReadSingle() };
            s.Position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Velocity = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Progress = r.ReadSingle(); s.WheelSpeed = r.ReadSingle(); s.Steer = r.ReadSingle();
            if (!Valid(s.Position) || !Valid(s.Velocity) || float.IsNaN(s.Rotation.w)) throw new InvalidDataException("snapshot");
            float m = Mathf.Sqrt(s.Rotation.x * s.Rotation.x + s.Rotation.y * s.Rotation.y + s.Rotation.z * s.Rotation.z + s.Rotation.w * s.Rotation.w);
            s.Rotation = m > 0.0001f ? new Quaternion(s.Rotation.x / m, s.Rotation.y / m, s.Rotation.z / m, s.Rotation.w / m) : Quaternion.identity;
            return s;
        }

        static bool Valid(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
                                        && Mathf.Abs(v.x) < 1e6f && Mathf.Abs(v.y) < 1e6f && Mathf.Abs(v.z) < 1e6f;
    }

    internal static class Packet
    {
        public static byte[] Build(Msg type, Action<BinaryWriter> body)
        {
            using (var ms = new MemoryStream(64))
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)type);
                body?.Invoke(w);
                w.Flush();
                return ms.ToArray();
            }
        }
    }

    /// <summary>
    /// Convierte el identificador de sala de Steam (64 bits) en un código corto.
    /// Los lobbies de Steam comparten siempre los 32 bits altos, así que el código
    /// suele quedar en 7 caracteres (p. ej. "K3F-9QZT").
    /// </summary>
    internal static class LobbyCode
    {
        const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32
        const ulong LobbyBase = 0x0186000000000000UL;

        public static string Encode(ulong lobbyId)
        {
            ulong v = lobbyId ^ LobbyBase;
            var sb = new StringBuilder();
            do { sb.Insert(0, Alphabet[(int)(v & 31)]); v >>= 5; } while (v != 0);
            string s = sb.ToString();
            if (s.Length > 3) s = s.Substring(0, 3) + "-" + s.Substring(3);
            return s;
        }

        public static bool TryDecode(string code, out ulong lobbyId)
        {
            lobbyId = 0;
            if (string.IsNullOrEmpty(code)) return false;
            ulong v = 0;
            int digits = 0;
            foreach (char raw in code.Trim().ToUpperInvariant())
            {
                char c = raw;
                if (c == '-' || c == ' ' || c == '_') continue;
                if (c == 'O') c = '0';
                if (c == 'I' || c == 'L') c = '1';
                int d = Alphabet.IndexOf(c);
                if (d < 0) return false;
                if (digits >= 13) return false;
                v = (v << 5) | (uint)d;
                digits++;
            }
            if (digits < 4) return false;
            lobbyId = v ^ LobbyBase;
            return true;
        }
    }
}
