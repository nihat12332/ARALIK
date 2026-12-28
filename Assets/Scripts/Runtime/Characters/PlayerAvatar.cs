using UnityEngine;

namespace Aralik
{
    /// <summary>Another player as seen in the world: body, torch, held item, steps and voice.</summary>
    public sealed class PlayerAvatar : MonoBehaviour
    {
        public PlayerInfo info;
        public CharacterRig rig;
        public Light torch;
        public Transform mouth;
        GameObject held;
        Item heldItem;
        Vector3 lastPosition;
        float speed;
        Vector3 velocity;
        float stepDistance;
        PlayerStatus shownStatus = PlayerStatus.Alive;
        CapsuleCollider body;
        float beamCheck;
        float beamRange = 20f;
        float updateDebt;

        public static PlayerAvatar Create(PlayerInfo info, Transform parent)
        {
            var go = new GameObject("Player " + info.id) { layer = 11 };
            go.transform.SetParent(parent, false);
            var avatar = go.AddComponent<PlayerAvatar>();
            avatar.info = info;
            avatar.rig = CharacterAsset.Get("oyuncu").Spawn(go.transform, true);
            avatar.rig.animator.Play("idle-subtle", 0f);
            avatar.mouth = avatar.rig.Bone("head");
            avatar.body = go.AddComponent<CapsuleCollider>();
            avatar.body.isTrigger = true;
            avatar.body.radius = 0.35f;
            avatar.body.height = 1.75f;
            avatar.body.center = new Vector3(0f, 0.88f, 0f);
            avatar.torch = LocalPlayer.MakeTorch(go.transform, false);
            info.avatar = avatar;
            avatar.lastPosition = info.pose.pos;
            avatar.Refresh(info);
            return avatar;
        }

        public void Refresh(PlayerInfo info)
        {
            Color tint = info.color;
            tint = tint.linear;
            tint.a = 1f;
            rig.material.SetColor("_Tint", tint);
        }

        void Update()
        {
            float delta = Time.deltaTime;
            bool visible = info.connected && info.loaded && !info.Has(PoseFlags.Hidden);
            rig.Show(visible);
            body.enabled = visible;
            torch.enabled = visible && info.Has(PoseFlags.Torch) && info.status == PlayerStatus.Alive;
            if (!info.connected || !info.loaded)
            {
                return;
            }
            Vector3 position = info.pose.pos;
            if (info.Has(PoseFlags.OnTrain) && TrainRuntime.I != null)
            {
                position = TrainRuntime.I.ToWorld(position);
            }
            transform.position = position;
            transform.rotation = Quaternion.Euler(0f, info.pose.yaw, 0f);
            Vector3 moved = position - lastPosition;
            lastPosition = position;
            if (moved.sqrMagnitude > 9f)
            {
                moved = Vector3.zero;
            }
            velocity = Vector3.Lerp(velocity, new Vector3(moved.x, 0f, moved.z) / Mathf.Max(delta, 0.001f), 1f - Mathf.Exp(-delta * 11f));
            speed = info.Has(PoseFlags.OnTrain) ? 0f : velocity.magnitude;
            Animate(delta, visible);
            Steps(moved);
            Beam(delta);
            Hold();
        }

        void Animate(float delta, bool visible)
        {
            RigAnimator a = rig.animator;
            if (info.status != shownStatus)
            {
                shownStatus = info.status;
                if (info.status == PlayerStatus.Dead)
                {
                    a.Shot("death-b", 0.15f, 0.2f, 1f, true);
                }
                else
                {
                    a.StopShot();
                }
            }
            if (info.status == PlayerStatus.Down)
            {
                a.Play("tired-kneeling", 0.4f);
                a.Layer(null, 0f);
            }
            else if (info.status == PlayerStatus.Alive)
            {
                bool backwards = speed > 0.3f && Vector3.Dot(velocity.normalized, transform.forward) < -0.4f;
                if (info.Has(PoseFlags.Swim))
                {
                    a.Move(speed > 0.4f ? "swim-fwd" : "swim-idle", 1f);
                }
                else if (info.Has(PoseFlags.Crouch))
                {
                    if (speed > 0.25f)
                    {
                        a.Move("crouch-walk", speed);
                    }
                    else
                    {
                        a.Play("crouch-idle");
                    }
                }
                else if (speed > 3.4f)
                {
                    a.Move("jog", speed, 0.2f, 0.75f);
                }
                else if (backwards)
                {
                    a.Move("walk-backwards", speed);
                }
                else if (speed > 0.25f)
                {
                    a.Move("walk", speed);
                }
                else
                {
                    a.Play(info.Has(PoseFlags.Helping) ? "fixing-kneeling" : "idle-subtle");
                }
                bool torchUp = info.Has(PoseFlags.Torch) && !info.Has(PoseFlags.Swim) && !info.Has(PoseFlags.Helping);
                a.Layer(torchUp ? "idle-torch" : null, torchUp ? 0.85f : 0f);
                a.pitch = info.pose.pitch;
            }
            // far bodies are animated less often
            updateDebt += delta;
            float distance = Vector3.Distance(Hearing.Position, transform.position);
            float interval = !visible ? 0.25f : distance > 30f ? 0.1f : distance > 15f ? 0.04f : 0f;
            if (updateDebt >= interval)
            {
                a.Tick(updateDebt);
                updateDebt = 0f;
            }
        }

        void Steps(Vector3 moved)
        {
            if (info.status != PlayerStatus.Alive || info.Has(PoseFlags.Swim) || info.Has(PoseFlags.Hidden) || info.Has(PoseFlags.OnTrain))
            {
                return;
            }
            stepDistance += new Vector2(moved.x, moved.z).magnitude;
            float stride = info.Has(PoseFlags.Crouch) ? 0.6f : speed > 3.4f ? 1.25f : 0.8f;
            if (stepDistance > stride)
            {
                stepDistance = 0f;
                Footsteps.Play(transform.position, info.Has(PoseFlags.Crouch) ? 0.25f : speed > 3.4f ? 1f : 0.55f, false);
            }
        }

        void Beam(float delta)
        {
            if (!torch.enabled)
            {
                return;
            }
            Transform t = torch.transform;
            t.position = info.Head + transform.forward * 0.22f - Vector3.up * 0.18f + transform.right * 0.16f;
            t.rotation = Quaternion.Euler(info.pose.pitch, info.pose.yaw, 0f);
            beamCheck -= delta;
            if (beamCheck <= 0f)
            {
                // unshadowed lights must not leak through walls: the beam ends where the wall is
                beamCheck = 0.1f;
                float far = 0f;
                Vector3 origin = info.Head;
                for (int i = 0; i < 5; i++)
                {
                    Vector3 spread = i == 0 ? Vector3.zero : new Vector3(i == 1 ? 1f : i == 2 ? -1f : 0f, i == 3 ? 1f : i == 4 ? -1f : 0f, 0f) * 0.32f;
                    Vector3 direction = t.rotation * (Vector3.forward + spread).normalized;
                    far = Mathf.Max(far, Physics.Raycast(origin, direction, out RaycastHit hit, 22f, 1 << 8) ? hit.distance : 22f);
                }
                beamRange = far + 1.2f;
            }
            torch.range = Mathf.Lerp(torch.range, beamRange, 1f - Mathf.Exp(-delta * 14f));
        }

        void Hold()
        {
            Item want = info.status == PlayerStatus.Alive ? info.pose.held : Item.None;
            if (want == heldItem)
            {
                return;
            }
            heldItem = want;
            if (held != null)
            {
                Destroy(held);
            }
            GameObject prefab = Bank.Prop(ItemTable.Of(want).prop);
            if (prefab == null)
            {
                return;
            }
            held = Instantiate(prefab, rig.Bone("hand_r"));
            held.transform.localPosition = new Vector3(0f, 0.09f, 0.03f);
            held.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            foreach (Collider c in held.GetComponentsInChildren<Collider>())
            {
                c.enabled = false;
            }
        }

        void OnDestroy()
        {
            if (info != null && info.avatar == this)
            {
                info.avatar = null;
            }
        }
    }

    /// <summary>Step sounds that depend on what is under the feet.</summary>
    public static class Footsteps
    {
        static readonly string[] names = { "step_carpet", "step_concrete", "step_wood", "step_metal", "step_tile", "step_gravel", "step_grass", "step_water" };
        static readonly float[] loud = { 0.62f, 1f, 1f, 1.35f, 1.05f, 1.25f, 0.8f, 1.4f };

        public static StepSound SurfaceAt(Vector3 position)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            if (runtime == null || runtime.level == null)
            {
                return StepSound.Concrete;
            }
            if (runtime.water != null && runtime.water.Depth(position) > 0.03f)
            {
                return StepSound.Water;
            }
            if (TrainRuntime.I != null && TrainRuntime.I.Contains(position))
            {
                return StepSound.Metal;
            }
            Vector2Int cell = runtime.level.CellOf(position);
            return SurfaceTable.Of(runtime.level.C(cell.x, cell.y).floorSurf).step;
        }

        public static void Play(Vector3 position, float volume, bool own)
        {
            StepSound surface = SurfaceAt(position);
            Sfx.At(names[(int)surface], position + Vector3.up * 0.05f, volume * (own ? 0.55f : 0.9f), 17f);
        }

        public static float Loudness(Vector3 position) => loud[(int)SurfaceAt(position)];
    }
}
