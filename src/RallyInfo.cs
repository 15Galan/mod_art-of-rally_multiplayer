using System.Collections.Generic;
using System.IO;

namespace ArtOfRallyMultiplayer
{
    /// <summary>
    /// Un rally por etapas en marcha: sus tramos ya sorteados, el tramo actual y los tiempos de cada
    /// piloto. Lo lleva el anfitrión y viaja en cada <see cref="RacePlan"/> (cada tramo es una
    /// carrera) y en <see cref="Msg.RallyState"/> al cerrarse cada tramo.
    /// </summary>
    internal sealed class RallyInfo
    {
        public int RallyId;
        public int Index;                   // tramo actual (0 = el primero)
        public int Damage = RallyConditions.DefaultDamage;
        public bool Over;                   // el rally ha terminado
        public readonly List<RallyStageInfo> Stages = new List<RallyStageInfo>();
        public readonly List<RallyDriver> Drivers = new List<RallyDriver>();

        public int StageCount => Stages.Count;
        public bool IsLastStage => Index >= Stages.Count - 1;

        public RallyDriver Driver(ulong id) => Drivers.Find(d => d.Id == id);

        public void Write(BinaryWriter w)
        {
            w.Write(RallyId); w.Write((byte)Index); w.Write((byte)Damage); w.Write(Over);
            w.Write((byte)Stages.Count);
            foreach (var s in Stages) { w.Write(s.Scene); w.Write(s.Forward); w.Write(s.Name ?? ""); w.Write(s.Weather); }
            w.Write((byte)Drivers.Count);
            foreach (var d in Drivers)
            {
                w.Write(d.Id); w.Write(d.Name ?? ""); w.Write(d.Car ?? ""); w.Write(d.Out);
                w.Write((byte)d.Times.Count);
                foreach (int t in d.Times) w.Write(t);
            }
        }

        public static RallyInfo Read(BinaryReader r)
        {
            var info = new RallyInfo { RallyId = r.ReadInt32(), Index = r.ReadByte(), Damage = r.ReadByte(), Over = r.ReadBoolean() };
            int n = r.ReadByte();
            if (n > RallyConditions.MaxStages) throw new InvalidDataException("rally stages");
            for (int i = 0; i < n; i++)
                info.Stages.Add(new RallyStageInfo { Scene = r.ReadInt32(), Forward = r.ReadBoolean(), Name = r.ReadString(), Weather = r.ReadInt32() });
            int drivers = r.ReadByte();
            for (int i = 0; i < drivers; i++)
            {
                var d = new RallyDriver { Id = r.ReadUInt64(), Name = r.ReadString(), Car = r.ReadString(), Out = r.ReadBoolean() };
                int times = r.ReadByte();
                if (times > RallyConditions.MaxStages) throw new InvalidDataException("rally times");
                for (int j = 0; j < times; j++) d.Times.Add(r.ReadInt32());
                info.Drivers.Add(d);
            }
            if (info.Index >= System.Math.Max(1, info.Stages.Count)) throw new InvalidDataException("rally index");
            return info;
        }

        /// <summary>
        /// Clasificación general: primero quienes siguen en el rally, por tiempo acumulado; después
        /// quienes lo abandonaron, los que más tramos terminaron primero.
        /// </summary>
        public List<RallyDriver> General()
        {
            var list = new List<RallyDriver>(Drivers);
            list.Sort((a, b) =>
            {
                if (a.Out != b.Out) return a.Out ? 1 : -1;
                if (a.Out) return b.Completed.CompareTo(a.Completed);
                return a.Total.CompareTo(b.Total);
            });
            return list;
        }
    }

    internal sealed class RallyStageInfo
    {
        public int Scene;
        public bool Forward;
        public string Name = "";
        public int Weather;
    }

    internal sealed class RallyDriver
    {
        public ulong Id;
        public string Name = "";
        public string Car = "";             // nombre del coche, para la clasificación
        /// <summary>Ha abandonado (o se ha ido): ya no corre los siguientes tramos.</summary>
        public bool Out;
        /// <summary>Tiempo de cada tramo cerrado, en ms; -1 en el que abandonó.</summary>
        public readonly List<int> Times = new List<int>();

        /// <summary>Tramos terminados.</summary>
        public int Completed => Times.FindAll(t => t >= 0).Count;

        /// <summary>Tiempo acumulado de los tramos terminados (ms).</summary>
        public long Total
        {
            get
            {
                long sum = 0;
                foreach (int t in Times) if (t >= 0) sum += t;
                return sum;
            }
        }

        /// <summary>Tiempo de un tramo (ms), o -1 si no lo terminó o aún no se ha cerrado.</summary>
        public int TimeAt(int stage) => stage >= 0 && stage < Times.Count ? Times[stage] : -1;
    }
}
