using System;
using System.Collections.Generic;
using Concentus;
using Concentus.Enums;
using UnityEngine;

namespace Aralik
{
    /// <summary>Microphone, Opus coding, positional playback, radio and the stolen voices of the announcer.</summary>
    public sealed class VoiceChat : MonoBehaviour
    {
        public const int Rate = 16000;
        const int Frame = 320;              // 20 ms
        const int PerPacket = 3;

        IOpusEncoder encoder;
        AudioClip microphone;
        string device;
        int readAt;
        readonly float[] block = new float[Frame];
        readonly byte[] coded = new byte[400];
        readonly NetWriter packet = new NetWriter();
        int framesInPacket;
        float hold;
        float noiseTimer;
        bool inLevel;
        bool failed;

        public bool Sending { get; private set; }
        public bool RadioKey { get; private set; }
        public float InputLevel { get; private set; }
        /// <summary>Tests feed a synthetic voice through this.</summary>
        public Func<float[], bool> testSource;

        sealed class Speaker
        {
            public IOpusDecoder decoder;
            public VoiceOut near, radio;
            public readonly List<float[]> stolen = new List<float[]>();
            public List<float> phrase;
            public float lastHeard;
            public float level;
        }

        readonly Dictionary<byte, Speaker> speakers = new Dictionary<byte, Speaker>();
        readonly float[] decoded = new float[Frame * 6];

        public void InLevel(bool on) => inLevel = on;

        public bool Talking(byte id) => speakers.TryGetValue(id, out Speaker s) && Time.unscaledTime - s.lastHeard < 0.35f;

        // ------------------------------------------------------------------ microphone

        void Update()
        {
            Session session = Game.I.session;
            bool wanted = Settings.Data.voiceChat && session != null && session.Online && !Application.isBatchMode || testSource != null;
            if (!wanted)
            {
                StopMicrophone();
                Sending = false;
                return;
            }
            if (testSource == null && microphone == null && !failed)
            {
                StartMicrophone();
            }
            bool talkKey = !(Game.I.ui?.Typing ?? false) && Controls.Talk.IsPressed();
            RadioKey = !(Game.I.ui?.Typing ?? false) && Controls.Radio.IsPressed();
            Capture(session, talkKey || RadioKey);
            foreach (KeyValuePair<byte, Speaker> item in speakers)
            {
                Speaker s = item.Value;
                s.level = Mathf.MoveTowards(s.level, 0f, Time.unscaledDeltaTime * 2f);
                if (s.phrase != null && Time.unscaledTime - s.lastHeard > 0.4f)
                {
                    Store(s);
                }
            }
        }

        void StartMicrophone()
        {
            if (Microphone.devices.Length == 0)
            {
                failed = true;
                return;
            }
            device = Array.IndexOf(Microphone.devices, Settings.Data.microphone) >= 0 ? Settings.Data.microphone : null;
            microphone = Microphone.Start(device, true, 2, Rate);
            readAt = 0;
            failed = microphone == null;
        }

        void StopMicrophone()
        {
            if (microphone != null)
            {
                Microphone.End(device);
                microphone = null;
            }
        }

        public void Restart()
        {
            StopMicrophone();
            failed = false;
        }

        void Capture(Session session, bool key)
        {
            if (testSource != null)
            {
                while (testSource(block))
                {
                    Process(session, true);
                }
                return;
            }
            if (microphone == null)
            {
                return;
            }
            int head = Microphone.GetPosition(device);
            int available = (head - readAt + microphone.samples) % microphone.samples;
            while (available >= Frame)
            {
                microphone.GetData(block, readAt);
                readAt = (readAt + Frame) % microphone.samples;
                available -= Frame;
                Process(session, key);
            }
        }

        void Process(Session session, bool key)
        {
            float sum = 0f;
            float gain = Settings.Data.micGain;
            for (int i = 0; i < Frame; i++)
            {
                block[i] = Mathf.Clamp(block[i] * gain, -1f, 1f);
                sum += block[i] * block[i];
            }
            float level = Mathf.Sqrt(sum / Frame);
            InputLevel = Mathf.Lerp(InputLevel, level, 0.3f);
            bool open = key || (Settings.Data.openMic && level > 0.018f);
            hold = open ? 0.25f : hold - Frame / (float)Rate;
            bool dead = session.Me != null && session.Me.status == PlayerStatus.Dead && session.InLevel;
            Sending = hold > 0f && !dead;
            if (!Sending)
            {
                if (framesInPacket > 0)
                {
                    Flush(session);
                }
                return;
            }
            if (encoder == null)
            {
                encoder = OpusCodecFactory.CreateEncoder(Rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
                encoder.Bitrate = 20000;
                encoder.Complexity = 4;
                encoder.UseInbandFEC = true;
                encoder.PacketLossPercent = 5;
            }
            int size = encoder.Encode(block.AsSpan(), Frame, coded.AsSpan(), coded.Length);
            packet.Byte(size).Bytes(coded, 0, size);
            if (++framesInPacket >= PerPacket)
            {
                Flush(session);
            }
            // creatures listen as well
            noiseTimer -= Frame / (float)Rate;
            if (inLevel && Settings.Data.creaturesHearMe && level > 0.03f && noiseTimer <= 0f && LocalPlayer.I != null)
            {
                noiseTimer = 0.45f;
                session.MakeNoise(LocalPlayer.I.transform.position, Mathf.Lerp(5f, 21f, Mathf.Clamp01(level * 5f)), NoiseKind.Voice);
            }
        }

        void Flush(Session session)
        {
            session.SendVoice(packet.data, packet.length, RadioKey);
            packet.Reset();
            framesInPacket = 0;
        }

        // ------------------------------------------------------------------ playback

        Speaker Of(PlayerInfo info)
        {
            if (!speakers.TryGetValue(info.id, out Speaker s))
            {
                s = new Speaker { decoder = OpusCodecFactory.CreateDecoder(Rate, 1) };
                speakers[info.id] = s;
            }
            if (s.near == null)
            {
                s.near = VoiceOut.Create("Voice " + info.id, false);
            }
            if (s.radio == null)
            {
                s.radio = VoiceOut.Create("Radio " + info.id, true);
            }
            return s;
        }

        public int received;

        public void Receive(PlayerInfo from, byte[] data, int start, int count, bool radio)
        {
            if (from == null || from.local)
            {
                return;
            }
            Speaker s = Of(from);
            int at = start;
            int end = start + count;
            float energy = 0f;
            int total = 0;
            while (at < end)
            {
                int size = data[at++];
                if (size == 0 || at + size > end)
                {
                    break;
                }
                int samples = s.decoder.Decode(new ReadOnlySpan<byte>(data, at, size), decoded.AsSpan(), Frame * 6, false);
                at += size;
                if (samples <= 0)
                {
                    continue;
                }
                received += samples;
                for (int i = 0; i < samples; i++)
                {
                    energy += decoded[i] * decoded[i];
                }
                total += samples;
                // everybody close by hears the mouth, the radio carries the rest
                s.near.Write(decoded, samples);
                if (radio)
                {
                    s.radio.Write(decoded, samples);
                }
                Remember(s, samples);
            }
            s.lastHeard = Time.unscaledTime;
            if (total > 0)
            {
                s.level = Mathf.Max(s.level, Mathf.Sqrt(energy / total));
            }
        }

        void LateUpdate()
        {
            Session session = Game.I.session;
            if (session == null)
            {
                return;
            }
            foreach (KeyValuePair<byte, Speaker> item in speakers)
            {
                if (!session.players.TryGetValue(item.Key, out PlayerInfo info) || item.Value.near == null)
                {
                    continue;
                }
                VoiceOut near = item.Value.near;
                bool place = inLevel && info.avatar != null && info.status != PlayerStatus.Dead && !(LocalPlayer.I != null && !LocalPlayer.I.Alive
                    && LocalPlayer.I.vitals.status == PlayerStatus.Dead && info.status == PlayerStatus.Dead);
                near.Place(place ? info.avatar.mouth.position : Hearing.Position, place);
            }
        }

        // ------------------------------------------------------------------ stolen voices

        /// <summary>Short phrases stay in memory only, for creatures that call with the voice of a friend.</summary>
        void Remember(Speaker s, int samples)
        {
            if (!Settings.Data.mimicVoices)
            {
                return;
            }
            s.phrase ??= new List<float>(Rate * 3);
            if (s.phrase.Count < Rate * 3)
            {
                for (int i = 0; i < samples; i++)
                {
                    s.phrase.Add(decoded[i]);
                }
            }
        }

        static void Store(Speaker s)
        {
            if (s.phrase.Count > Rate * 6 / 10)
            {
                s.stolen.Add(s.phrase.ToArray());
                if (s.stolen.Count > 6)
                {
                    s.stolen.RemoveAt(0);
                }
            }
            s.phrase = null;
        }

        VoiceOut mimic;

        /// <summary>Plays a remembered phrase of a team mate from a creature, or a recorded call for help.</summary>
        public void Mimic(Vector3 position, int seed)
        {
            var options = new List<float[]>();
            if (Settings.Data.mimicVoices)
            {
                foreach (Speaker s in speakers.Values)
                {
                    options.AddRange(s.stolen);
                }
            }
            if (options.Count == 0)
            {
                Sfx.At("mimic_call_" + Loc.Language, position, 1f, 38f);
                return;
            }
            float[] phrase = options[seed % options.Count];
            if (mimic == null)
            {
                mimic = VoiceOut.Create("Stolen voice", false);
                mimic.Distort();
            }
            mimic.Place(position, true);
            mimic.Write(phrase, phrase.Length);
        }

        void OnDestroy() => StopMicrophone();
    }

    /// <summary>Audio source fed from a ring buffer.</summary>
    public sealed class VoiceOut : MonoBehaviour
    {
        const int Size = VoiceChat.Rate * 4;
        readonly float[] ring = new float[Size];
        volatile int write, read;
        volatile bool running;
        AudioSource source;
        bool radio;
        int prebuffer;

        public static VoiceOut Create(string name, bool radio)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Game.I.transform, false);
            var voice = go.AddComponent<VoiceOut>();
            voice.radio = radio;
            AudioSource source = go.AddComponent<AudioSource>();
            voice.source = source;
            source.loop = true;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
            source.spatialBlend = radio ? 0f : 1f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Sfx.Falloff);
            source.maxDistance = 32f;
            source.minDistance = 1.6f;
            source.clip = AudioClip.Create(name, VoiceChat.Rate, 1, VoiceChat.Rate, true, voice.Read);
            if (radio)
            {
                go.AddComponent<AudioHighPassFilter>().cutoffFrequency = 520f;
                go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 2900f;
                go.AddComponent<AudioDistortionFilter>().distortionLevel = 0.42f;
                source.bypassListenerEffects = true;
            }
            source.Play();
            return voice;
        }

        /// <summary>Something is wrong with this voice.</summary>
        public void Distort()
        {
            source.pitch = 0.93f;
            var echo = gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 90f;
            echo.decayRatio = 0.22f;
            echo.wetMix = 0.4f;
            source.maxDistance = 42f;
        }

        public void Place(Vector3 position, bool spatial)
        {
            transform.position = position;
            source.spatialBlend = radio || !spatial ? 0f : 1f;
        }

        public void Write(float[] data, int count)
        {
            int free = Size - 1 - (write - read + Size) % Size;
            count = Mathf.Min(count, free);
            int at = write;
            for (int i = 0; i < count; i++)
            {
                ring[at] = data[i];
                at = (at + 1) % Size;
            }
            write = at;
        }

        void Update()
        {
            source.volume = Settings.Data.voices * (radio ? 0.55f : 1f);
            float muffled = radio || source.spatialBlend < 0.5f ? 0f : Hearing.Muffle(transform.position);
            if (!radio)
            {
                Hearing.Filter(source, muffled);
                source.volume *= Mathf.Lerp(1f, 0.45f, muffled);
            }
        }

        /// <summary>Audio thread. Waits for a small cushion before it starts so that jitter stays inaudible.</summary>
        void Read(float[] data)
        {
            int available = (write - read + Size) % Size;
            if (!running)
            {
                prebuffer = available;
                if (prebuffer < VoiceChat.Rate * 9 / 100)
                {
                    Array.Clear(data, 0, data.Length);
                    return;
                }
                running = true;
            }
            int at = read;
            for (int i = 0; i < data.Length; i++)
            {
                if (at == write)
                {
                    data[i] = 0f;
                    running = false;
                    continue;
                }
                data[i] = ring[at];
                at = (at + 1) % Size;
            }
            read = at;
        }
    }
}
