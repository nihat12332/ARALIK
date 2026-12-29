using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>What happens inside the head of the local player: screen response, false sounds and people who are not there.</summary>
    public sealed class Feelings : MonoBehaviour
    {
        float pain;
        float ripple;
        float alarm;
        float black;
        float blackTarget;
        float falseTimer = 20f;
        float figureTimer = 40f;
        float pulse;
        ParticleSystem dust;
        ParticleSystem bubbles;

        sealed class Phantom
        {
            public CharacterRig rig;
            public float life;
            public float watched;
            public bool walks;
            public float dissolve;
        }

        readonly List<Phantom> phantoms = new List<Phantom>();

        public float Sway { get; private set; }

        public void Pain(float amount, Vector3 from) => pain = Mathf.Min(1f, pain + 0.35f + amount);
        public void Ripple(float amount) => ripple = Mathf.Max(ripple, amount);

        /// <summary>Something has noticed somebody.</summary>
        public void Alarm(Vector3 where)
        {
            float distance = Vector3.Distance(Hearing.Position, where);
            alarm = Mathf.Max(alarm, Mathf.InverseLerp(38f, 6f, distance));
            if (distance < 24f)
            {
                Sfx.Flat("sting", Mathf.InverseLerp(26f, 4f, distance) * 0.8f * Settings.Data.scares);
            }
        }

        public void Blackout(float target) => blackTarget = target;
        public void BlackoutNow(float value) => black = blackTarget = value;

        public void Clear()
        {
            pain = ripple = alarm = 0f;
            foreach (Phantom phantom in phantoms)
            {
                if (phantom.rig != null)
                {
                    Destroy(phantom.rig.gameObject);
                }
            }
            phantoms.Clear();
        }

        void Update()
        {
            float delta = Time.deltaTime;
            black = Mathf.MoveTowards(black, blackTarget, Time.unscaledDeltaTime * 1.6f);
            ScreenFeature.Blackout = black;
            LocalPlayer player = LocalPlayer.I;
            LevelRuntime runtime = LevelRuntime.Current;
            if (player == null || runtime == null || !runtime.ready || Game.I.phase != Game.Phase.Playing)
            {
                ScreenFeature.Unease = ScreenFeature.Damage = ScreenFeature.Underwater = ScreenFeature.Static = 0f;
                return;
            }
            float calm = Settings.Data.reduceFlashes ? 0.5f : 1f;
            float unease = player.Alive ? player.vitals.Unease : 0f;
            pain = Mathf.MoveTowards(pain, 0f, delta * 0.7f);
            ripple = Mathf.MoveTowards(ripple, 0f, delta * 0.45f);
            alarm = Mathf.MoveTowards(alarm, 0f, delta * 0.25f);
            pulse = Mathf.Max(0f, Mathf.Sin(Time.time * Mathf.Lerp(2f, 5.5f, unease)));
            float hurt = player.vitals.status == PlayerStatus.Down ? 0.85f : Mathf.Clamp01((45f - player.vitals.hp) / 45f) * 0.7f;
            ScreenFeature.Unease = Mathf.Clamp01(Mathf.Max(unease * 0.95f, player.fear * 0.5f) + ripple * 0.7f + alarm * 0.25f) * Mathf.Lerp(0.5f, 1f, Settings.Data.cameraEffects) * calm;
            ScreenFeature.Damage = Mathf.Clamp01(Mathf.Max(pain, hurt));
            ScreenFeature.Pulse = pulse;
            ScreenFeature.Underwater = Hearing.I != null && Hearing.I.under ? 1f : 0f;
            ScreenFeature.Static = player.vitals.status == PlayerStatus.Dead ? 0.12f : 0f;
            Sway = Mathf.Sin(Time.time * 0.7f) * unease * 2.2f * Settings.Data.cameraEffects;
            if (Hearing.I != null)
            {
                Hearing.I.dizzy = Mathf.Max(ripple * 0.6f, player.vitals.status == PlayerStatus.Down ? 0.75f : unease > 0.75f ? (unease - 0.75f) * 1.6f : 0f);
            }
            runtime.look?.SetUnease(unease, unease > 0.55f ? (unease - 0.55f) * 1.7f : ripple * 0.4f, pulse);
            runtime.zones.unease = Mathf.Max(0f, unease - 0.6f) * 0.5f * calm;
            Surroundings(player);
            if (player.Alive)
            {
                FalseSounds(player, unease, delta);
                Figures(player, runtime, unease, delta);
            }
            Phantoms(player, runtime, delta);
        }

        void Surroundings(LocalPlayer player)
        {
            if (dust == null)
            {
                dust = Fx.Dust(Game.I.transform);
                bubbles = Fx.Bubbles(Game.I.transform);
            }
            bool under = Hearing.I != null && Hearing.I.under;
            dust.transform.position = player.Eye;
            bubbles.transform.position = player.Eye + player.Aim * 0.3f - Vector3.up * 0.15f;
            if (under && Random.value < Time.deltaTime * 3f)
            {
                bubbles.Emit(Random.Range(1, 5));
            }
        }

        // ------------------------------------------------------------------ sounds that nobody else hears

        void FalseSounds(LocalPlayer player, float unease, float delta)
        {
            if (unease < 0.22f)
            {
                return;
            }
            falseTimer -= delta * (0.4f + unease * 1.4f);
            if (falseTimer > 0f)
            {
                return;
            }
            falseTimer = Random.Range(9f, 22f);
            Vector3 behind = player.transform.position - Quaternion.Euler(0f, player.yaw + Random.Range(-60f, 60f), 0f) * Vector3.forward * Random.Range(2.5f, 7f);
            float roll = Random.value;
            if (roll < 0.36f)
            {
                StartCoroutine(FalseSteps(behind, player));
            }
            else if (roll < 0.62f)
            {
                Sfx.At("whisper", behind + Vector3.up * 1.6f, 0.55f + unease * 0.4f, 13f);
            }
            else if (roll < 0.74f)
            {
                Sfx.At("breath", player.Eye - player.Aim * 0.5f, 0.6f, 6f);
            }
            else if (roll < 0.86f)
            {
                Sfx.At("knock", behind + Vector3.up, 0.6f, 18f);
            }
            else if (unease > 0.5f)
            {
                Sfx.At("door_open", behind + Vector3.up, 0.6f, 18f);
            }
        }

        System.Collections.IEnumerator FalseSteps(Vector3 from, LocalPlayer player)
        {
            int count = Random.Range(3, 8);
            Vector3 at = from;
            for (int i = 0; i < count; i++)
            {
                Vector3 to = player.transform.position - at;
                to.y = 0f;
                at += to.normalized * Mathf.Min(0.8f, Mathf.Max(0f, to.magnitude - 1.3f));
                Footsteps.Play(at, 0.65f, false);
                yield return new WaitForSeconds(Random.Range(0.42f, 0.55f));
            }
        }

        // ------------------------------------------------------------------ silhouettes

        void Figures(LocalPlayer player, LevelRuntime runtime, float unease, float delta)
        {
            if (unease < 0.4f || phantoms.Count > 1)
            {
                return;
            }
            figureTimer -= delta * (0.5f + unease);
            if (figureTimer > 0f)
            {
                return;
            }
            figureTimer = Random.Range(24f, 55f);
            for (int i = 0; i < 24; i++)
            {
                Vector2 c = Random.insideUnitCircle.normalized * Random.Range(9f, 22f);
                Vector3 p = player.transform.position + new Vector3(c.x, 0f, c.y);
                if (!runtime.nav.Snap(p, out Vector3 spot, NavUse.Walk, 3))
                {
                    continue;
                }
                Vector3 to = spot + Vector3.up * 1.4f - player.Eye;
                float angle = Vector3.Angle(player.Aim, to);
                if (angle > 30f && angle < 95f && runtime.occlusion.Clear(player.Eye, spot + Vector3.up * 1.4f))
                {
                    Appear(spot, Random.Range(0, 1 << 16), false);
                    return;
                }
            }
        }

        /// <summary>A dark shape that disappears as soon as somebody pays attention.</summary>
        public void Appear(Vector3 where, int seed, bool shared)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            var random = new System.Random(seed);
            CharacterRig rig = CharacterAsset.Get(random.NextDouble() < 0.7 ? "oyuncu" : "konuk").Spawn(runtime.transform, true);
            rig.material.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.022f));
            rig.material.SetFloat("_Rim", 1.4f);
            rig.material.DisableKeyword("_EMISSION");
            rig.Shadows(false);
            Vector3 eye = Hearing.Position;
            Vector3 to = eye - where;
            rig.transform.SetPositionAndRotation(where, Quaternion.Euler(0f, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0f));
            bool walks = random.NextDouble() < 0.4;
            if (walks)
            {
                rig.transform.rotation *= Quaternion.Euler(0f, random.NextDouble() < 0.5 ? 90f : -90f, 0f);
            }
            string[] poses = { "idle-a", "idle-subtle", "tired-hunched", "pray", "idle-listening" };
            rig.animator.Play(walks ? "walk-relaxed" : poses[random.Next(poses.Length)], 0f);
            phantoms.Add(new Phantom { rig = rig, life = shared ? 16f : 9f, walks = walks });
        }

        void Phantoms(LocalPlayer player, LevelRuntime runtime, float delta)
        {
            for (int i = phantoms.Count - 1; i >= 0; i--)
            {
                Phantom p = phantoms[i];
                if (p.rig == null)
                {
                    phantoms.RemoveAt(i);
                    continue;
                }
                p.life -= delta;
                Vector3 body = p.rig.transform.position + Vector3.up * 1.3f;
                Vector3 to = body - player.Eye;
                float distance = to.magnitude;
                bool seen = Vector3.Angle(player.Aim, to) < 24f && runtime.occlusion.Clear(player.Eye, body);
                p.watched += seen ? delta * (distance < 9f ? 3f : 1f) : 0f;
                if (p.walks)
                {
                    Vector3 step = p.rig.transform.forward * (1.1f * delta);
                    if (runtime.nav.Straight(p.rig.transform.position, p.rig.transform.position + p.rig.transform.forward * 0.5f))
                    {
                        p.rig.transform.position += step;
                    }
                    else
                    {
                        p.life = Mathf.Min(p.life, 0.2f);
                    }
                }
                bool vanish = p.life <= 0f || p.watched > 1.1f || distance < 5f;
                if (vanish)
                {
                    if (p.dissolve <= 0f && seen)
                    {
                        Sfx.At("whisper", body, 0.5f, 18f);
                        player.fear = Mathf.Max(player.fear, 0.6f);
                    }
                    p.dissolve += delta * 3.2f;
                    p.rig.material.SetFloat("_Dissolve", Mathf.Clamp01(p.dissolve));
                    if (p.dissolve >= 1f)
                    {
                        Destroy(p.rig.gameObject);
                        phantoms.RemoveAt(i);
                        continue;
                    }
                }
                p.rig.animator.Tick(delta);
            }
        }
    }
}
