using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>First person hands: gloved arms of the field suit, the torch on the left and the selected item on the right.</summary>
    public sealed class ViewModel : MonoBehaviour
    {
        LocalPlayer player;
        Transform torchHand, itemHand;
        GameObject torchModel, itemModel;
        Item shownItem = (Item)255;
        float swayX, swayY;
        float raise;
        float push;
        float bobPhase;
        Light flame;
        bool visible = true;

        public static readonly Vector3 TorchPlace = new Vector3(0.19f, -0.185f, 0.36f);
        public static readonly Quaternion TorchTurn = Quaternion.Euler(-4f, -5f, 0f);

        public static Vector3 ItemPlace(Item item)
        {
            switch (ItemTable.Of(item).grip)
            {
                case Grip.Handle: return new Vector3(-0.23f, -0.19f, 0.45f);
                case Grip.Palm: return new Vector3(-0.2f, -0.22f, 0.4f);
                default: return new Vector3(-0.22f, -0.2f, 0.4f);
            }
        }

        public static ViewModel Create(Transform eye, LocalPlayer player)
        {
            var go = new GameObject("Hands");
            go.transform.SetParent(eye, false);
            var model = go.AddComponent<ViewModel>();
            model.player = player;
            model.torchHand = new GameObject("Torch hand").transform;
            model.torchHand.SetParent(go.transform, false);
            model.itemHand = new GameObject("Item hand").transform;
            model.itemHand.SetParent(go.transform, false);
            return model;
        }

        public void Refresh()
        {
            if (torchModel == null)
            {
                torchModel = HandRig.Torch(torchHand);
            }
            Item item = player.bag.Held;
            if (item == shownItem)
            {
                return;
            }
            shownItem = item;
            raise = 0f;
            if (itemModel != null)
            {
                Destroy(itemModel);
                itemModel = null;
            }
            itemModel = item == Item.None ? null : HandRig.Thing(itemHand, item);
        }

        public void Show(bool on) => visible = on;

        void LateUpdate()
        {
            float delta = Time.deltaTime;
            bool show = visible && player.Alive && player.hiding == null && !player.Frozen;
            torchHand.gameObject.SetActive(show && player.torchOn && !player.swimming);
            itemHand.gameObject.SetActive(show);
            visible = true;
            if (!show)
            {
                return;
            }
            raise = Mathf.MoveTowards(raise, 1f, delta * 4f);
            Vector2 look = player.bot == null && Controls.Look != null ? Controls.Look.ReadValue<Vector2>() : Vector2.zero;
            swayX = Mathf.Lerp(swayX, Mathf.Clamp(-look.x * 0.004f, -0.04f, 0.04f), 1f - Mathf.Exp(-delta * 9f));
            swayY = Mathf.Lerp(swayY, Mathf.Clamp(-look.y * 0.004f, -0.04f, 0.04f), 1f - Mathf.Exp(-delta * 9f));
            float speed = new Vector2(player.velocity.x, player.velocity.z).magnitude;
            bobPhase += speed * delta * 3.6f;
            float amount = Mathf.Clamp01(speed / 4f) * Settings.Data.headBob;
            var bob = new Vector3(Mathf.Cos(bobPhase * 0.5f) * 0.012f, -Mathf.Abs(Mathf.Sin(bobPhase * 0.5f)) * 0.016f, 0f) * amount;
            // hands move back in front of walls instead of poking through them
            float near = Physics.Raycast(player.Eye, player.Aim, out RaycastHit hit, 0.75f, LocalPlayer.Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 0.75f;
            push = Mathf.Lerp(push, (0.75f - near) * 0.62f, 1f - Mathf.Exp(-delta * 12f));
            var sway = new Vector3(swayX, swayY, -push);
            float lowered = player.sprinting ? 0.06f : 0f;
            torchHand.localPosition = TorchPlace + new Vector3(0f, -lowered, 0f) + bob + sway;
            torchHand.localRotation = TorchTurn * Quaternion.Euler(swayY * 220f, -swayX * 220f, 0f);
            float rise = (1f - Mathf.SmoothStep(0f, 1f, raise)) * 0.25f;
            itemHand.localPosition = ItemPlace(shownItem) + new Vector3(0f, -rise - lowered, 0f) + new Vector3(-bob.x, bob.y, 0f) + sway;
            itemHand.localRotation = Quaternion.identity;
            Flame(show && player.lighter && shownItem == Item.Lighter);
        }

        void Flame(bool on)
        {
            if (on && flame == null)
            {
                var go = new GameObject("Flame");
                go.transform.SetParent(itemHand, false);
                flame = go.AddComponent<Light>();
                flame.type = LightType.Point;
                flame.range = 5.5f;
                flame.color = new Color(1f, 0.62f, 0.28f);
                flame.shadows = LightShadows.None;
            }
            if (flame != null)
            {
                flame.enabled = on;
                flame.intensity = 1.2f + Mathf.PerlinNoise(Time.time * 9f, 1f) * 0.7f;
            }
        }
    }
}
