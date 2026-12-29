using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Aralik
{
    /// <summary>The player on this machine: movement, senses, pockets and hands.</summary>
    public sealed partial class LocalPlayer : MonoBehaviour
    {
        public static LocalPlayer I;

        public readonly Bag bag = new Bag();
        public readonly Vitals vitals = new Vitals();
        public Camera view;
        public Light torch;
        public ViewModel hands;
        public CharacterController body;
        public float yaw, pitch;
        public bool crouched, grounded, sprinting, swimming, torchOn = true, helping, masked, vested, lighter;
        public EntityView hiding;
        public bool onTrain;
        public bool Frozen;                 // cut scenes, loading
        public Vector3 velocity;
        public float maskLeft = 100f;

        float eyeHeight = 1.62f;
        float vertical;
        float bob, stride, lean, landing, shake, fovKick;
        float fallFrom;
        Vector3 smoothMove;
        Session Net => Game.I.session;
        LevelRuntime Level => LevelRuntime.Current;

        const float StandHeight = 1.78f, CrouchHeight = 1.02f;

        public Vector3 Eye => view.transform.position;
        public Vector3 Aim => view.transform.forward;
        public Vector3 Feet => transform.position;
        public bool Alive => vitals.status == PlayerStatus.Alive;

        public static LocalPlayer Create(Transform parent)
        {
            var go = new GameObject("Local player") { layer = 11 };
            go.transform.SetParent(parent, false);
            I = go.AddComponent<LocalPlayer>();
            I.Build();
            return I;
        }

        void Build()
        {
            body = gameObject.AddComponent<CharacterController>();
            body.radius = 0.27f;
            body.height = StandHeight;
            body.center = new Vector3(0f, StandHeight * 0.5f, 0f);
            body.stepOffset = 0.32f;
            body.slopeLimit = 52f;
            body.skinWidth = 0.03f;
            body.minMoveDistance = 0f;
            var eye = new GameObject("Eye") { tag = "MainCamera" };
            eye.transform.SetParent(transform, false);
            view = eye.AddComponent<Camera>();
            view.nearClipPlane = 0.045f;
            view.farClipPlane = 120f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.allowHDR = true;
            view.allowMSAA = false;
            view.useOcclusionCulling = false;
            UniversalAdditionalCameraData extra = view.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing = true;
            Quality.Smooth(view);
            extra.requiresDepthOption = CameraOverrideOption.UsePipelineSettings;
            eye.AddComponent<Hearing>();
            torch = MakeTorch(eye.transform, true);
            hands = ViewModel.Create(eye.transform, this);
            bag.Changed += () => hands.Refresh();
        }

        public static Light MakeTorch(Transform parent, bool local)
        {
            var go = new GameObject("Torch");
            go.transform.SetParent(parent, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 24f;
            light.spotAngle = 62f;
            light.innerSpotAngle = 9f;
            light.intensity = 46f;
            light.color = new Color(1f, 0.955f, 0.86f);
            light.cookie = Bank.Texture("Global/cookie");
            light.shadows = LightShadows.None;
            light.shadowStrength = 1f;
            light.shadowNearPlane = 0.12f;
            light.renderMode = LightRenderMode.ForcePixel;
            go.AddComponent<UniversalAdditionalLightData>();
            return light;
        }

        // ------------------------------------------------------------------ life cycle

        public void Spawn(Vector3 position, float facing, bool keepBag)
        {
            Leave();
            if (!keepBag)
            {
                bag.Clear();
                vitals.sanity = 100f;
                vitals.battery = 100f;
            }
            else
            {
                bag.RemoveLevelItems();
                vitals.battery = Mathf.Max(vitals.battery, 45f);
            }
            vitals.Reset();
            swimming = crouched = helping = onTrain = false;
            transform.SetParent(Game.I.transform, true);
            Teleport(position, facing);
            Resize(StandHeight);
            pitch = 0f;
            LevelLook.Dress(view);
            torchOn = true;
            Frozen = false;
            hands.Refresh();
        }

        public void Teleport(Vector3 position, float facing)
        {
            body.enabled = false;
            transform.position = position + Vector3.up * 0.04f;
            yaw = facing;
            velocity = smoothMove = Vector3.zero;
            vertical = 0f;
            fallFrom = position.y;
            body.enabled = true;
        }

        /// <summary>The train moves everything that stands inside of it.</summary>
        public void Carry(Vector3 by)
        {
            body.enabled = false;
            transform.position += by;
            fallFrom += by.y;
            body.enabled = true;
        }

        public Pose CurrentPose()
        {
            PoseFlags flags = PoseFlags.None;
            void Set(PoseFlags flag, bool on)
            {
                if (on)
                {
                    flags |= flag;
                }
            }
            Set(PoseFlags.Torch, torch.enabled);
            Set(PoseFlags.Crouch, crouched);
            Set(PoseFlags.Sprint, sprinting);
            Set(PoseFlags.Grounded, grounded);
            Set(PoseFlags.Hidden, hiding != null);
            Set(PoseFlags.Swim, swimming);
            Set(PoseFlags.Helping, helping);
            Set(PoseFlags.OnTrain, onTrain);
            Set(PoseFlags.Mask, masked);
            Set(PoseFlags.Vest, vested);
            Set(PoseFlags.Talking, Game.I.voice != null && Game.I.voice.Sending);
            Set(PoseFlags.OnRadio, Game.I.voice != null && Game.I.voice.Sending && Game.I.voice.RadioKey);
            Vector3 position = transform.position;
            if (onTrain && TrainRuntime.I != null)
            {
                position = TrainRuntime.I.ToLocal(position);
            }
            return new Pose { pos = position, yaw = yaw, pitch = pitch, flags = flags, held = bag.Held, time = Net != null ? Net.Now : 0f };
        }

        void Update()
        {
            if (Level == null || !Level.ready || Game.I.phase != Game.Phase.Playing)
            {
                return;
            }
            float delta = Time.deltaTime;
            bool typing = Game.I.ui != null && Game.I.ui.Blocks;
            if (bot != null)
            {
                bot(this, delta);
            }
            if (vitals.status == PlayerStatus.Dead)
            {
                Spectate(delta, typing);
                Body(delta);
                return;
            }
            Look(typing);
            if (!Frozen)
            {
                if (hiding == null)
                {
                    Move(delta, typing);
                }
                if (!typing || bot != null)
                {
                    Actions(delta);
                }
            }
            Body(delta);
            Torch(delta);
            Camera(delta);
        }

        /// <summary>Tests steer the player through this hook instead of the keyboard.</summary>
        public Action<LocalPlayer, float> bot;
        public bool botCrouch;
        public Vector2 botMove;
        public bool botSprint;

        // ------------------------------------------------------------------ looking and moving

        void Look(bool typing)
        {
            if (typing || bot != null)
            {
                return;
            }
            Vector2 look = Controls.Look.ReadValue<Vector2>() * Settings.Data.sensitivity * 1.9f;
            float zoom = view.fieldOfView / 70f;
            yaw = Mathf.Repeat(yaw + look.x * zoom, 360f);
            pitch = Mathf.Clamp(pitch + (Settings.Data.invertY ? look.y : -look.y) * zoom, -86f, 86f);
        }

        void Move(float delta, bool typing)
        {
            Vector2 input = bot != null ? botMove : typing ? Vector2.zero : Vector2.ClampMagnitude(Controls.Move.ReadValue<Vector2>(), 1f);
            if (helping)
            {
                input = Vector2.zero;
            }
            bool down = vitals.status == PlayerStatus.Down;
            if (climbTime >= 0f)
            {
                TickClimb(delta);
                return;
            }
            float depth = Level.water != null ? Level.water.Depth(transform.position) : -10f;
            bool wasSwimming = swimming;
            swimming = depth > (swimming ? 1.18f : 1.32f);
            if (swimming != wasSwimming)
            {
                Sfx.At("splash", transform.position, 0.8f, 26f);
                Net?.MakeNoise(transform.position, 12f, NoiseKind.Step);
                Level.water.Ripple(transform.position, 0.5f);
                Resize(swimming ? CrouchHeight : crouched ? CrouchHeight : StandHeight);
            }
            if (swimming)
            {
                Swim(input, delta, depth, typing);
                return;
            }
            Stance(typing, down);
            bool wantSprint = bot != null ? botSprint : !typing && Held(Controls.Sprint, Settings.Data.toggleSprint, ref sprintLatch, input.y > 0.1f);
            sprinting = wantSprint && input.y > 0.1f && !crouched && !down && !vitals.exhausted && vitals.stamina > 1f && depth < 0.7f;
            float speed = down ? 0.55f : crouched ? 1.35f : sprinting ? 4.75f : 2.55f;
            if (vitals.hp < 30f)
            {
                speed *= 0.86f;
            }
            if (depth > 0.15f)
            {
                speed *= Mathf.Lerp(0.92f, 0.55f, Mathf.Clamp01(depth / 1.2f));
            }
            if (bag.Held == Item.FuelCan)
            {
                speed *= 0.88f;
            }
            if (input.y < 0f)
            {
                speed *= 0.82f;
            }
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 target = facing * new Vector3(input.x, 0f, input.y) * speed;
            smoothMove = Vector3.Lerp(smoothMove, target, 1f - Mathf.Exp(-delta * (grounded ? 12f : 3f)));
            bool jump = bot == null && !typing && Controls.Jump.WasPressedThisFrame();
            if (!crouched && !down && input.y > 0.3f && (jump || bot != null) && TryClimb(facing * Vector3.forward, 1.2f, 0.34f))
            {
                return;
            }
            if (grounded)
            {
                if (vertical < 0f)
                {
                    vertical = -2.5f;
                }
                if (jump && !crouched && !down && vitals.stamina > 12f)
                {
                    vertical = 3.9f;
                    vitals.stamina -= 9f;
                    grounded = false;
                }
            }
            else
            {
                vertical -= 15.5f * delta;
            }
            Vector3 before = transform.position;
            CollisionFlags hit = body.Move((smoothMove + Vector3.up * vertical) * delta);
            bool wasGrounded = grounded;
            grounded = body.isGrounded;
            if ((hit & CollisionFlags.Above) != 0 && vertical > 0f)
            {
                vertical = 0f;
            }
            velocity = (transform.position - before) / Mathf.Max(delta, 0.0001f);
            if (!grounded)
            {
                fallFrom = Mathf.Max(fallFrom, transform.position.y);
            }
            else
            {
                if (!wasGrounded)
                {
                    Land(fallFrom - transform.position.y);
                }
                fallFrom = transform.position.y;
            }
            Rescue();
            if (depth > 0.05f && new Vector2(velocity.x, velocity.z).sqrMagnitude > 0.4f && UnityEngine.Random.value < delta * 5f)
            {
                Level.water.Ripple(transform.position, 0.16f);
            }
            Steps(delta, down);
        }

        // ------------------------------------------------------------------ climbing

        Vector3 climbFrom, climbTo;
        float climbTime = -1f, climbLength;

        /// <summary>Pulls the body onto a ledge in front of it: out of a pool, over a box, back up from a pit.</summary>
        bool TryClimb(Vector3 direction, float reach, float least)
        {
            const QueryTriggerInteraction skip = QueryTriggerInteraction.Ignore;
            Vector3 feet = transform.position;
            float radius = body.radius;
            Vector3 up = Vector3.up;
            float knee = swimming ? Mathf.Max(0.5f, least) : 0.45f;
            if (!Physics.SphereCast(feet + up * knee, 0.14f, direction, out _, radius + 0.32f, Solid, skip))
            {
                return false;
            }
            Vector3 probe = feet + direction * (radius + 0.45f) + up * (reach + 0.3f);
            if (Physics.CheckSphere(probe, 0.18f, Solid, skip) || Physics.Linecast(feet + up * (body.height * 0.8f), new Vector3(feet.x, probe.y, feet.z), Solid, skip)
                || !Physics.SphereCast(probe, 0.16f, -up, out RaycastHit top, reach + 0.1f, Solid, skip))
            {
                return false;
            }
            float rise = top.point.y - feet.y;
            if (rise < Mathf.Max(0.34f, least) || rise > reach || top.normal.y < 0.75f)
            {
                return false;
            }
            Vector3 stand = new Vector3(probe.x, top.point.y + 0.03f, probe.z);
            if (Physics.CheckCapsule(stand + up * (radius + 0.03f), stand + up * (CrouchHeight - radius), radius * 0.9f, Solid, skip))
            {
                return false;
            }
            climbFrom = feet;
            climbTo = stand;
            climbTime = 0f;
            climbLength = 0.36f + rise * 0.26f;
            vitals.stamina = Mathf.Max(0f, vitals.stamina - 7f);
            smoothMove = Vector3.zero;
            vertical = 0f;
            Sfx.At("cloth", feet + up, 0.7f, 12f);
            Net?.MakeNoise(feet, 7f, NoiseKind.Step);
            Resize(CrouchHeight);
            return true;
        }

        void TickClimb(float delta)
        {
            climbTime += delta;
            float k = Mathf.Clamp01(climbTime / climbLength);
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 1.45f));
            float over = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.35f) / 0.65f));
            Vector3 p = Vector3.Lerp(climbFrom, climbTo, over);
            p.y = Mathf.Lerp(climbFrom.y, climbTo.y, lift);
            velocity = (p - transform.position) / Mathf.Max(delta, 0.0001f);
            body.enabled = false;
            transform.position = p;
            body.enabled = true;
            fallFrom = p.y;
            if (k < 1f)
            {
                return;
            }
            climbTime = -1f;
            swimming = false;
            grounded = true;
            velocity = Vector3.zero;
            // stay low where there is no room to stand up
            bool low = !RoomToStand(p);
            crouched = low;
            crouchLatch = low;
            Resize(low ? CrouchHeight : StandHeight);
        }

        bool sprintLatch, crouchLatch;

        static bool Held(UnityEngine.InputSystem.InputAction action, bool toggle, ref bool latch, bool keep)
        {
            if (!toggle)
            {
                latch = false;
                return action.IsPressed();
            }
            if (action.WasPressedThisFrame())
            {
                latch = !latch;
            }
            latch &= keep;
            return latch;
        }

        void Stance(bool typing, bool down)
        {
            bool want = down || (bot == null && !typing && Held(Controls.Crouch, Settings.Data.toggleCrouch, ref crouchLatch, true))
                || (typing && crouched) || (bot != null && botCrouch);
            if (want == crouched)
            {
                return;
            }
            if (!want && !RoomToStand(transform.position))
            {
                crouchLatch = true;
                return;     // no room to stand up
            }
            crouched = want;
            Resize(crouched ? CrouchHeight : StandHeight);
        }

        public const int Solid = (1 << 8) | (1 << 9) | (1 << 10);

        /// <summary>A body that just fits between a box and the ceiling could not move any more, so a little air is part of it.</summary>
        static bool RoomToStand(Vector3 feet) =>
            !Physics.SphereCast(feet + Vector3.up * 0.4f, 0.24f, Vector3.up, out _, StandHeight + 0.08f - 0.64f, Solid, QueryTriggerInteraction.Ignore);

        void Resize(float height)
        {
            body.height = height;
            body.center = new Vector3(0f, height * 0.5f, 0f);
        }

        void Swim(Vector2 input, float delta, float depth, bool typing)
        {
            crouched = sprinting = false;
            Quaternion facing = Quaternion.Euler(depth > 1.75f ? pitch : Mathf.Max(0f, pitch) * 0.8f, yaw, 0f);
            Vector3 target = facing * new Vector3(input.x, 0f, input.y);
            // pushing against the edge of a pool is enough to get out
            if (input.y > 0.3f && depth < 2.1f && TryClimb(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, depth + 0.85f, depth - 1.1f))
            {
                return;
            }
            bool up = bot == null && !typing && Controls.Jump.IsPressed();
            bool dive = bot == null && !typing && Controls.Crouch.IsPressed();
            target.y += up ? 0.9f : dive && !vested ? -0.9f : 0f;
            bool fast = !typing && bot == null && Controls.Sprint.IsPressed() && vitals.stamina > 2f && input.sqrMagnitude > 0.1f;
            sprinting = fast;
            target *= fast ? 2.5f : 1.55f;
            // bodies float slowly to a height where the eyes are above the surface
            float rest = depth - 1.42f;
            float buoyancy = vested ? 1.6f : 0.55f;
            if (!dive && target.y > -0.4f)
            {
                target.y += Mathf.Clamp(rest, -0.6f, 1f) * buoyancy;
            }
            if (rest < 0f && target.y > 0f)
            {
                target.y = Mathf.Min(target.y, Mathf.Max(0f, rest + 0.3f));
            }
            smoothMove = Vector3.Lerp(smoothMove, target, 1f - Mathf.Exp(-delta * 3.2f));
            Vector3 before = transform.position;
            body.Move(smoothMove * delta);
            velocity = (transform.position - before) / Mathf.Max(delta, 0.0001f);
            vertical = 0f;
            fallFrom = transform.position.y;
            grounded = false;
            stride += velocity.magnitude * delta;
            if (stride > (fast ? 1.7f : 1.5f))
            {
                stride = 0f;
                bool surface = depth < 1.9f;
                Sfx.At(surface ? "swim" : "swim_under", transform.position + Vector3.up, 0.5f, 15f);
                Net?.MakeNoise(transform.position, surface ? (fast ? 15f : 8f) : (fast ? 9f : 4f), NoiseKind.Step);
                if (surface)
                {
                    Level.water.Ripple(transform.position, 0.32f);
                }
            }
        }

        void Steps(float delta, bool down)
        {
            if (!grounded)
            {
                return;
            }
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            stride += speed * delta;
            bob += speed * delta;
            float length = down ? 0.9f : crouched ? 0.62f : sprinting ? 1.3f : 0.82f;
            if (stride < length || speed < 0.2f)
            {
                return;
            }
            stride = 0f;
            float volume = down ? 0.12f : crouched ? 0.16f : sprinting ? 0.85f : 0.45f;
            Footsteps.Play(transform.position, volume, true);
            float loud = (down ? 1f : crouched ? 2.2f : sprinting ? 17f : 7f) * Footsteps.Loudness(transform.position);
            Net?.MakeNoise(transform.position, loud, NoiseKind.Step);
            Game.I.Stats.Step(length, sprinting);
        }

        void Land(float height)
        {
            if (height < 0.35f)
            {
                return;
            }
            landing = Mathf.Clamp01(height / 2.5f);
            Footsteps.Play(transform.position, Mathf.Clamp01(0.5f + height * 0.3f), true);
            Net?.MakeNoise(transform.position, 6f + height * 4f, NoiseKind.Impact);
            if (height > 3.6f)
            {
                Hurt((height - 3f) * 14f, HurtKind.Fall, transform.position);
            }
        }

        /// <summary>Safety net: nobody stays stuck below the world.</summary>
        void Rescue()
        {
            if (onTrain)
            {
                return;
            }
            LevelBlueprint level = Level.level;
            float floor = level.FloorAt(transform.position);
            if (transform.position.y < floor - 6f || !level.In(Mathf.FloorToInt(transform.position.x / level.cs), Mathf.FloorToInt(transform.position.z / level.cs)))
            {
                Vector3 safe = Level.nav.Snap(transform.position, out Vector3 point, NavUse.Walk, 24) ? point : level.start;
                Teleport(safe, yaw);
            }
        }

        // ------------------------------------------------------------------ body functions

        float senseTimer;
        float brightness = 1f;
        public float Brightness => brightness;
        public float fear;                  // set by creatures in sight, 0 to 1
        float heartTimer;
        bool drowning;

        void Body(float delta)
        {
            senseTimer -= delta;
            if (senseTimer <= 0f)
            {
                senseTimer = 0.25f;
                brightness = Level.Brightness(Eye);
            }
            if (vitals.status == PlayerStatus.Down)
            {
                Bleed(delta);
                return;
            }
            if (vitals.status == PlayerStatus.Dead)
            {
                return;
            }
            float hard = 0.7f + 0.3f * Game.I.Difficulty;
            // stamina
            if (sprinting)
            {
                vitals.stamina = Mathf.Max(0f, vitals.stamina - delta * (swimming ? 13f : 11.5f));
                if (vitals.stamina <= 0f)
                {
                    vitals.exhausted = true;
                    Sfx.Flat("breath", 0.7f);
                }
            }
            else
            {
                float rest = velocity.sqrMagnitude < 0.3f ? 20f : 12f;
                vitals.stamina = Mathf.Min(100f, vitals.stamina + delta * rest * (vitals.hp < 30f ? 0.6f : 1f));
                vitals.exhausted &= vitals.stamina < 28f;
            }
            // breath
            bool under = swimming && Level.water.Depth(Eye) > 0.02f;
            Hearing.I.under = under;
            if (under)
            {
                vitals.breath = Mathf.Max(0f, vitals.breath - delta * (sprinting ? 6.2f : 4.4f));
                if (vitals.breath <= 0f)
                {
                    drowning = true;
                    Damage(delta * 13f, HurtKind.Drown);
                }
            }
            else
            {
                if (drowning || vitals.breath < 30f)
                {
                    Sfx.Flat("gasp", 0.9f);
                    drowning = false;
                    vitals.breath = Mathf.Max(vitals.breath, 31f);
                }
                vitals.breath = Mathf.Min(100f, vitals.breath + delta * 32f);
            }
            // sanity
            bool alone = Net != null && Net.ConnectedCount > 1 && !NearFriend(16f);
            float lit = brightness + (torch.enabled ? 0.28f : 0f) + (lighter ? 0.12f : 0f);
            float drain = 0f;
            drain += Mathf.Clamp01(1f - lit / 0.22f) * 0.55f;
            drain += alone ? 0.10f : 0f;
            drain += fear * 2.6f;
            drain += hiding != null ? 0.12f : 0f;
            drain += Level.level.endless ? 0.05f : 0f;
            float recover = lit > 0.5f && fear < 0.05f ? (NearFriend(8f) ? 0.55f : 0.28f) : 0f;
            float ceiling = Net != null && Net.ConnectedCount > 1 ? 92f : 86f;
            if (drain > 0.02f)
            {
                vitals.sanity = Mathf.Max(0f, vitals.sanity - drain * hard * delta);
            }
            else if (vitals.sanity < ceiling)
            {
                vitals.sanity = Mathf.Min(ceiling, vitals.sanity + recover * delta);
            }
            fear = Mathf.MoveTowards(fear, 0f, delta * 0.8f);
            // wounds close on their own only to a point
            if (vitals.hp < 38f && Time.time - vitals.lastHurt > 9f)
            {
                vitals.hp = Mathf.Min(38f, vitals.hp + delta * 1.6f);
            }
            if (masked)
            {
                maskLeft -= delta * 0.9f;
                if (maskLeft <= 0f)
                {
                    masked = false;
                    Game.I.ui?.Toast("toast.mask.empty");
                }
            }
            Hazards(delta);
            Heart(delta);
        }

        void Heart(float delta)
        {
            float stress = Mathf.Max(fear, vitals.Unease * 0.8f, vitals.hp < 35f ? 0.7f : 0f);
            heartTimer -= delta;
            if (stress > 0.25f && heartTimer <= 0f)
            {
                heartTimer = Mathf.Lerp(1.1f, 0.48f, stress);
                Sfx.Flat("heart", stress * 0.6f);
            }
        }

        void Hazards(float delta)
        {
            if (hiding != null)
            {
                return;
            }
            foreach (EntityView hazard in Level.hazards)
            {
                if (!hazard.Hurts(transform.position, Eye, out HurtKind kind, out float rate))
                {
                    continue;
                }
                if (kind == HurtKind.Gas && masked)
                {
                    maskLeft -= delta * 1.4f;
                    continue;
                }
                Damage(rate * delta, kind);
                if (kind == HurtKind.Electric && UnityEngine.Random.value < delta * 6f)
                {
                    Kick(0.5f);
                    Sfx.At("spark", transform.position, 0.8f, 16f);
                }
                if (kind == HurtKind.Void)
                {
                    // what is wrong here gets into the head first
                    vitals.sanity = Mathf.Max(0f, vitals.sanity - delta * 5f);
                    if (UnityEngine.Random.value < delta * 1.6f)
                    {
                        Game.I.feelings?.Ripple(0.3f);
                    }
                }
                if (kind == HurtKind.Gas && UnityEngine.Random.value < delta * 0.5f)
                {
                    Sfx.Flat("cough", 0.8f);
                    Net?.MakeNoise(transform.position, 9f, NoiseKind.Voice);
                }
            }
        }

        public bool NearFriend(float radius)
        {
            if (Net == null)
            {
                return false;
            }
            foreach (PlayerInfo info in Net.players.Values)
            {
                if (!info.local && info.Active && (info.pose.pos - transform.position).sqrMagnitude < radius * radius)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Continuous damage without direction.</summary>
        void Damage(float amount, HurtKind kind)
        {
            vitals.lastHurt = Time.time;
            vitals.lastKind = kind;
            vitals.hp -= amount * Game.I.DamageScale;
            if (vitals.hp <= 0f)
            {
                GoDown(kind);
            }
        }

        public void Hurt(float amount, HurtKind kind, Vector3 from)
        {
            if (vitals.status != PlayerStatus.Alive || Invulnerable)
            {
                return;
            }
            if (kind == HurtKind.Mind)
            {
                // reason, not blood
                vitals.sanity = Mathf.Max(0f, vitals.sanity - amount);
                fear = 1f;
                Game.I.feelings?.Ripple(0.8f);
                return;
            }
            if (hiding != null)
            {
                LeaveHiding();
            }
            Damage(amount, kind);
            vitals.sanity = Mathf.Max(0f, vitals.sanity - amount * 0.12f);
            Kick(Mathf.Clamp01(amount / 40f));
            Game.I.feelings?.Pain(Mathf.Clamp01(amount / 50f), from);
            Sfx.Flat(kind == HurtKind.Creature ? "hit" : "hurt", 0.9f);
            Net?.MakeNoise(transform.position, 11f, NoiseKind.Voice);
        }

        public bool Invulnerable;

        void GoDown(HurtKind kind)
        {
            if (vitals.status != PlayerStatus.Alive || Invulnerable)
            {
                vitals.hp = Mathf.Max(vitals.hp, 1f);
                return;
            }
            LeaveHiding();
            helping = false;
            vitals.hp = 0f;
            vitals.status = PlayerStatus.Down;
            bool friends = false;
            foreach (PlayerInfo info in Net.players.Values)
            {
                friends |= !info.local && info.Active;
            }
            vitals.bleed = friends ? 70f - Game.I.Difficulty * 10f : bag.Has(Item.MedKit) || bag.Has(Item.Bandage) ? 14f : 3.5f;
            Resize(CrouchHeight);
            Sfx.Flat("bodyfall", 0.9f);
            Game.I.Stats.downs++;
            Game.I.LocalStatusChanged();
        }

        float selfAid;

        void Bleed(float delta)
        {
            vitals.bleed -= delta;
            Hearing.I.under = false;
            // somebody who still has bandages can patch himself up once
            Item aid = bag.Has(Item.MedKit) ? Item.MedKit : bag.Has(Item.Bandage) ? Item.Bandage : Item.None;
            bool pressed = bot == null && Controls.Interact.IsPressed() && !Game.I.ui.Blocks;
            if (aid != Item.None && pressed)
            {
                selfAid += delta / 4.5f;
                Game.I.ui.Progress(selfAid);
                if (selfAid >= 1f)
                {
                    bag.Remove(aid);
                    selfAid = 0f;
                    Rise(aid == Item.MedKit ? 60f : 28f);
                    return;
                }
            }
            else
            {
                selfAid = 0f;
            }
            if (vitals.bleed <= 0f)
            {
                vitals.status = PlayerStatus.Dead;
                Save.Data.deaths++;
                Save.Write();
                DropEverything();
                Game.I.LocalStatusChanged();
            }
        }

        void Rise(float hp)
        {
            vitals.status = PlayerStatus.Alive;
            vitals.hp = hp;
            crouched = false;
            crouchLatch = false;
            Resize(StandHeight);
            Game.I.LocalStatusChanged();
        }

        public void Revived(PlayerInfo by)
        {
            if (vitals.status != PlayerStatus.Down)
            {
                return;
            }
            Rise(45f);
            Game.I.ui?.Toast("toast.revived", by != null ? by.name : "");
        }

        void DropEverything()
        {
            for (int i = 0; i < Bag.Size; i++)
            {
                Bag.Slot slot = bag.slots[i];
                if (slot.count > 0)
                {
                    Vector2 c = UnityEngine.Random.insideUnitCircle * 0.6f;
                    Net?.DropItem(slot.item, slot.count, GroundBelow(transform.position + new Vector3(c.x, 0.5f, c.y)), UnityEngine.Random.value * 360f, 0);
                }
            }
            bag.Clear();
        }

        public Vector3 GroundBelow(Vector3 from)
        {
            return Physics.Raycast(from, Vector3.down, out RaycastHit hit, 8f, (1 << 8) | (1 << 9), QueryTriggerInteraction.Ignore)
                ? hit.point + Vector3.up * 0.01f : new Vector3(from.x, Level.level.FloorAt(from), from.z);
        }

        // ------------------------------------------------------------------ torch and camera

        float flickerUntil;
        float torchReach = 7f;

        public static float TorchPower(float distance) => 46f * Mathf.Clamp(Mathf.Pow(distance / 5.5f, 1.55f), 0.055f, 1f);

        public void DisturbTorch(float seconds) => flickerUntil = Mathf.Max(flickerUntil, Time.time + seconds);

        void Torch(float delta)
        {
            bool usable = vitals.battery > 0f && vitals.status == PlayerStatus.Alive;
            bool on = torchOn && usable;
            if (on)
            {
                vitals.battery = Mathf.Max(0f, vitals.battery - delta * 100f / (330f - Game.I.Difficulty * 45f));
                if (vitals.battery <= 0f)
                {
                    Sfx.Flat("torch", 0.6f);
                    Game.I.ui?.Toast("toast.battery");
                }
            }
            float power = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(vitals.battery / 22f));
            if (vitals.battery < 9f && Mathf.PerlinNoise(Time.time * 9f, 2f) < 0.38f)
            {
                power *= 0.25f;
            }
            if (Time.time < flickerUntil)
            {
                power *= Mathf.PerlinNoise(Time.time * 22f, 5f) < 0.5f ? 0.08f : 0.9f;
            }
            torch.enabled = on && hiding == null;
            // eyes adapt: the beam is dimmed on surfaces right in front of the player
            float ahead = Physics.Raycast(Eye, Aim, out RaycastHit wall, 7f, Solid, QueryTriggerInteraction.Ignore) ? wall.distance : 7f;
            torchReach = Mathf.Lerp(torchReach, ahead, 1f - Mathf.Exp(-delta * 7f));
            torch.intensity = TorchPower(torchReach) * power;
            Transform t = torch.transform;
            t.localPosition = new Vector3(0.17f, -0.20f, 0.10f);
            // the hand follows the view with a small delay
            Quaternion target = Quaternion.LookRotation(view.transform.TransformPoint(new Vector3(0f, 0f, 9f)) - t.position);
            t.rotation = Quaternion.Slerp(t.rotation, target, 1f - Mathf.Exp(-delta * 16f));
            bool shadow = Quality.TorchShadows(0);
            torch.shadows = shadow ? (Settings.Data.shadows == 2 ? LightShadows.Soft : LightShadows.Hard) : LightShadows.None;
            Shader.SetGlobalFloat("_TorchOn", torch.enabled ? 1f : 0f);
        }

        public void Kick(float amount) => shake = Mathf.Min(1f, shake + amount);

        void Camera(float delta)
        {
            float target = hiding != null ? hiding.EyeHeight : vitals.status == PlayerStatus.Down ? 0.45f
                : crouched ? 0.88f : swimming ? 1.42f : 1.62f;
            eyeHeight = Mathf.Lerp(eyeHeight, target, 1f - Mathf.Exp(-delta * 9f));
            float moving = Mathf.Clamp01(new Vector2(velocity.x, velocity.z).magnitude / 4.5f) * (grounded ? 1f : 0f);
            float amount = Settings.Data.headBob * moving;
            float phase = bob * Mathf.PI / (sprinting ? 1.3f : crouched ? 0.62f : 0.82f);
            var offset = new Vector3(Mathf.Cos(phase * 0.5f) * 0.022f, Mathf.Abs(Mathf.Sin(phase * 0.5f)) * 0.042f - 0.02f, 0f) * amount;
            float breathing = Mathf.Sin(Time.time * (vitals.exhausted ? 5.4f : 1.5f)) * (vitals.exhausted ? 0.012f : 0.003f);
            landing = Mathf.MoveTowards(landing, 0f, delta * 3.4f);
            offset.y += breathing - Mathf.Sin(landing * Mathf.PI) * 0.16f;
            float side = Vector3.Dot(velocity, transform.right);
            lean = Mathf.Lerp(lean, -side * 0.28f * Settings.Data.headBob, 1f - Mathf.Exp(-delta * 6f));
            shake = Mathf.MoveTowards(shake, 0f, delta * 1.9f);
            float s = shake * shake * 5f * (Settings.Data.reduceFlashes ? 0.35f : 1f) * Settings.Data.cameraShake;
            var jitter = new Vector3(Mathf.PerlinNoise(Time.time * 23f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 21f) - 0.5f, Mathf.PerlinNoise(Time.time * 19f, 9f) - 0.5f) * s;
            float roll = lean + (vitals.status == PlayerStatus.Down ? 14f : 0f) + (Game.I.feelings != null ? Game.I.feelings.Sway : 0f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Transform eye = view.transform;
            eye.localPosition = new Vector3(0f, eyeHeight, 0f) + offset;
            eye.localRotation = Quaternion.Euler(pitch + jitter.x, jitter.y, roll + jitter.z);
            fovKick = Mathf.Lerp(fovKick, sprinting && !swimming ? 5f : 0f, 1f - Mathf.Exp(-delta * 5f));
            view.fieldOfView = Mathf.Clamp(Settings.Data.fov, 50f, 100f) + fovKick;
        }

        // ------------------------------------------------------------------ hiding

        public void HideIn(EntityView place)
        {
            hiding = place;
            helping = false;
            body.enabled = false;
            transform.position = place.HidePoint;
            yaw = place.transform.eulerAngles.y;
            pitch = 0f;
            velocity = smoothMove = Vector3.zero;
            crouched = false;
        }

        public void LeaveHiding()
        {
            if (hiding == null)
            {
                return;
            }
            EntityView place = hiding;
            hiding = null;
            Net?.Interact(place.def.id, 0);
            Vector3 front = place.transform.position + place.transform.forward * 0.95f;
            Vector3 safe = Level.nav.Snap(front, out Vector3 point, NavUse.Walk, 4) ? point : front;
            Teleport(safe, yaw);
        }

        void Leave()
        {
            hiding = null;
            if (Hearing.I != null)
            {
                Hearing.I.under = false;
                Hearing.I.dizzy = 0f;
            }
        }

        // ------------------------------------------------------------------ watching the others

        int watched;
        float orbit = 15f;

        void Spectate(float delta, bool typing)
        {
            torch.enabled = false;
            hands.Show(false);
            var alive = new List<PlayerInfo>();
            foreach (PlayerInfo info in Net.players.Values)
            {
                if (!info.local && info.connected && info.loaded && info.status != PlayerStatus.Dead)
                {
                    alive.Add(info);
                }
            }
            if (alive.Count == 0)
            {
                return;
            }
            if (!typing && Controls.Use.WasPressedThisFrame())
            {
                watched++;
            }
            if (!typing && Controls.Throw.WasPressedThisFrame())
            {
                watched += alive.Count - 1;
            }
            PlayerInfo target = alive[watched % alive.Count];
            Watching = target;
            if (!typing)
            {
                Vector2 look = Controls.Look.ReadValue<Vector2>() * Settings.Data.sensitivity * 1.9f;
                yaw += look.x;
                orbit = Mathf.Clamp(orbit - look.y, -30f, 65f);
            }
            Vector3 focus = target.Head;
            if (target.Has(PoseFlags.OnTrain) && target.avatar != null)
            {
                focus = target.avatar.transform.position + Vector3.up * 1.6f;
            }
            Vector3 back = Quaternion.Euler(orbit, yaw, 0f) * Vector3.back;
            float reach = Physics.SphereCast(focus, 0.18f, back, out RaycastHit hit, 2.4f, 1 << 8) ? Mathf.Max(0.3f, hit.distance) : 2.4f;
            body.enabled = false;
            transform.position = focus + back * reach - Vector3.up * eyeHeight;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            view.transform.localPosition = Vector3.up * eyeHeight;
            view.transform.rotation = Quaternion.LookRotation(focus - view.transform.position);
        }

        public PlayerInfo Watching { get; private set; }

        void OnDestroy()
        {
            if (I == this)
            {
                I = null;
            }
        }
    }
}
