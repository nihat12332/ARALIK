using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    [Flags]
    public enum PoseFlags : ushort
    {
        None = 0,
        Torch = 1,
        Crouch = 2,
        Sprint = 4,
        Grounded = 8,
        Hidden = 16,
        Talking = 32,
        OnRadio = 64,
        Swim = 128,
        Helping = 256,      // reviving, opening, working on something
        OnTrain = 512,      // position is relative to the train
        Mask = 1024,
        Vest = 2048,
    }

    public enum PlayerStatus : byte { Alive, Down, Dead }

    public struct Pose
    {
        public Vector3 pos;
        public float yaw;
        public float pitch;
        public PoseFlags flags;
        public Item held;
        public float time;
    }

    /// <summary>What every peer knows about a player.</summary>
    public sealed class PlayerInfo
    {
        public byte id;
        public string name = "";
        public Color32 color = new Color32(200, 200, 200, 255);
        public string guid = "";
        public bool local;
        public bool connected = true;
        public bool ready;
        public bool loaded;
        public bool atExit;
        public PlayerStatus status;
        public float hp = 100f;
        public float sanity = 100f;
        public int ping;
        public int peer = -1;           // link id on the host
        public Pose pose;
        public PlayerAvatar avatar;
        public float leftAt;
        public string copy = "";         // which running copy of the game, see Session.instance
        public bool mayReturn;          // host: the connection broke, he did not leave on purpose
        public byte[] bag;              // kept by the host for players who come back
        public int bagLevel = -1;       // level the bag has been reported from
        public bool returned;           // host: has come back and still needs the bag
        public int score;               // things found, shown at the end

        readonly List<Pose> buffer = new List<Pose>();

        public bool Has(PoseFlags flag) => (pose.flags & flag) != 0;
        public bool Active => connected && loaded && status == PlayerStatus.Alive;
        public Vector3 Head => pose.pos + Vector3.up * (Has(PoseFlags.Crouch) ? 1.0f : status == PlayerStatus.Alive ? 1.58f : 0.35f);
        public Vector3 Aim => Quaternion.Euler(pose.pitch, pose.yaw, 0f) * Vector3.forward;

        public void Push(Pose next)
        {
            if (buffer.Count > 0 && next.time <= buffer[buffer.Count - 1].time)
            {
                return;
            }
            buffer.Add(next);
            if (buffer.Count > 24)
            {
                buffer.RemoveAt(0);
            }
        }

        /// <summary>Interpolated a little in the past so that jitter does not show.</summary>
        public void Sample(float time)
        {
            if (buffer.Count == 0)
            {
                return;
            }
            if (buffer.Count == 1 || time <= buffer[0].time)
            {
                pose = buffer[0];
                return;
            }
            for (int i = buffer.Count - 1; i > 0; i--)
            {
                Pose a = buffer[i - 1];
                Pose b = buffer[i];
                if (time < a.time && i > 1)
                {
                    continue;
                }
                float k = Mathf.InverseLerp(a.time, b.time, time);
                if (time > b.time)
                {
                    // short extrapolation, then stand still
                    k = 1f + Mathf.Min((time - b.time) / Mathf.Max(0.02f, b.time - a.time), 2f) * 0.6f;
                }
                bool jump = (a.pos - b.pos).sqrMagnitude > 16f || ((a.flags ^ b.flags) & PoseFlags.OnTrain) != 0;
                pose = b;
                if (!jump)
                {
                    pose.pos = Vector3.LerpUnclamped(a.pos, b.pos, k);
                    pose.yaw = Mathf.LerpAngle(a.yaw, b.yaw, Mathf.Clamp01(k));
                    pose.pitch = Mathf.LerpAngle(a.pitch, b.pitch, Mathf.Clamp01(k));
                }
                return;
            }
        }

        public void ClearPoses() => buffer.Clear();

        public static readonly Color32[] Palette =
        {
            new Color32(214, 208, 196, 255), new Color32(222, 128, 46, 255), new Color32(74, 128, 172, 255), new Color32(120, 148, 84, 255),
            new Color32(186, 66, 58, 255), new Color32(206, 178, 74, 255), new Color32(128, 98, 150, 255), new Color32(70, 146, 138, 255),
        };
    }

    /// <summary>Everything that describes the current run. Sent to every client before a level loads.</summary>
    [Serializable]
    public sealed class RunInfo
    {
        public Biome biome;
        public ulong seed;
        public int difficulty = 1;      // 0 calm, 1 normal, 2 hard, 3 nightmare
        public bool endless;
        public int depth = 1;           // campaign: level number, endless: floors survived + 1
        public int tapes;               // bit per level
        public int anchors;
        public int flags;               // decisions, see RunFlags
        public int players = 1;         // the level is scaled for this many
        public int first = -1;          // host only: difficulty the endless mode has started with

        public const int FlagStairs = 1;            // left the office through the fire stairs
        public const int FlagHelped = 2;            // followed the guest's request in the hotel
        public const int FlagRefused = 4;
        public const int FlagTeam8 = 8;             // found all of team 8

        public void Write(NetWriter w)
        {
            w.Byte((int)biome).ULong(seed).Byte(difficulty).Bool(endless).UShort(depth).UShort(tapes).UShort(anchors).Int(flags).Byte(players);
        }

        public void Read(NetReader r)
        {
            biome = (Biome)r.Byte();
            seed = r.ULong();
            difficulty = r.Byte();
            endless = r.Bool();
            depth = r.UShort();
            tapes = r.UShort();
            anchors = r.UShort();
            flags = r.Int();
            players = r.Byte();
        }

        public RunInfo Copy() => (RunInfo)MemberwiseClone();

        public static int Count(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1)
            {
                count++;
            }
            return count;
        }
    }
}
