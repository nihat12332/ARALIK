using UnityEngine;

namespace Aralik
{
    /// <summary>Machines, switches, valves, consoles, bells... One model with small state driven parts.</summary>
    public sealed class DeviceView : EntityView
    {
        Transform part;
        LoopSound hum;
        Light lamp;
        float turned;
        float shake;
        Transform body;

        protected override void Setup()
        {
            body = Model(def.prop)?.transform;
            if (body != null)
            {
                body.localScale = Vector3.one * def.scale;
            }
            switch (def.kind)
            {
                case EntityKind.Valve:
                    part = Model("vana_kolu")?.transform;
                    if (part != null)
                    {
                        part.localPosition = new Vector3(0f, 0.2f - 0.168f, 0.27f) * def.scale;
                        part.localScale = Vector3.one * def.scale;
                    }
                    break;
                case EntityKind.Generator:
                    hum = Sfx.Loop("generator", transform, 0.9f, 34f);
                    break;
                case EntityKind.Pump:
                    hum = Sfx.Loop("pump", transform, 0.7f, 26f);
                    break;
                case EntityKind.Breakers:
                case EntityKind.FuseBox:
                    hum = Sfx.Loop("transformer", transform, 0.45f, 12f);
                    break;
                case EntityKind.Radio:
                    hum = Sfx.Loop("radio_noise", transform, 0.5f, 15f);
                    break;
                case EntityKind.Phone:
                    hum = Sfx.Loop("phone_ring", transform, 0.8f, 26f);
                    break;
                case EntityKind.Console:
                case EntityKind.Station:
                    hum = Sfx.Loop("anchor", transform, 0.7f, 20f);
                    break;
            }
            if (body == null)
            {
                Trigger(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1f, 1f));
            }
        }

        protected override void Apply(bool instant)
        {
            bool on = On;
            if (hum != null)
            {
                hum.level = on ? 1f : 0f;
            }
            Shade(on ? 0 : 255, 0f);
            if (instant)
            {
                turned = Angle;
                Turn();
                return;
            }
            shake = 0.25f;
            if (def.kind == EntityKind.Register && state == 4)
            {
                Save.Achieve("exact_change");
            }
            string sound = def.kind == EntityKind.Valve ? "valve" : def.kind == EntityKind.Generator ? (on ? "engine_start" : "engine_stop")
                : def.kind == EntityKind.Bell ? "bell" : def.kind == EntityKind.FuseBox ? "fuse"
                : def.kind == EntityKind.Breakers || def.kind == EntityKind.Switch ? "switch" : def.kind == EntityKind.Console && on ? "power_up" : null;
            if (sound != null)
            {
                Sfx.At(sound, transform.position + Vector3.up * 0.5f, 0.9f, 24f);
            }
        }

        /// <summary>Devices light up and hum when their state says so.</summary>
        bool On
        {
            get
            {
                switch (def.kind)
                {
                    case EntityKind.Generator: return state >= 100;
                    case EntityKind.FuseBox: return state >= Mathf.Max(1, def.a);
                    case EntityKind.Phone:
                    case EntityKind.Radio:
                    case EntityKind.Breakers:
                    case EntityKind.Switch:
                    case EntityKind.Console:
                    case EntityKind.Pump: return state != 0;
                    case EntityKind.Station: return state >= 8;
                    default: return true;
                }
            }
        }

        float Angle => def.kind == EntityKind.Valve ? state * -90f : def.text == "lever" ? state * 180f : 0f;

        void Turn()
        {
            if (def.text == "lever" && body != null)
            {
                // thrown over to the other side
                body.localRotation = Quaternion.Euler(0f, turned, 0f);
            }
            if (part != null)
            {
                // the wheel spins around its hub
                Vector3 hub = new Vector3(0f, 0.2f, 0.27f) * def.scale;
                part.localRotation = Quaternion.Euler(0f, 0f, turned);
                part.localPosition = hub + part.localRotation * (new Vector3(0f, -0.168f, 0f) * def.scale);
            }
        }

        void Update()
        {
            if (Mathf.Abs(turned - Angle) > 0.1f)
            {
                turned = Mathf.MoveTowards(turned, Angle, Time.deltaTime * 130f);
                Turn();
            }
            if (shake > 0f)
            {
                shake -= Time.deltaTime;
            }
            if (def.kind == EntityKind.Generator && body != null && state >= 100)
            {
                body.localPosition = new Vector3(Mathf.Sin(Time.time * 71f), Mathf.Abs(Mathf.Sin(Time.time * 53f)), 0f) * 0.0025f;
            }
        }

        public override void Cue(int code)
        {
            string sound = code == 1 ? "pad_no" : code == 2 ? "pad_ok" : code == 3 ? "bell" : "switch";
            Sfx.At(sound, transform.position + Vector3.up * 0.4f, 0.9f, 22f);
            Game.I.ui?.PanelResult(this, code);
        }

        public override bool Usable => def.c != 99 && !(def.kind == EntityKind.Console && def.text == "stabiliser" && state != 0);

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 0f;
            Session net = Net;
            switch (def.kind)
            {
                case EntityKind.Generator:
                    if (state >= 100)
                    {
                        possible = false;
                        return Loc.T("prompt.generator.on");
                    }
                    if (state >= def.a)
                    {
                        hold = 2.4f;
                        return Loc.T("prompt.generator.start");
                    }
                    possible = player.bag.Has(Item.FuelCan);
                    hold = 3f;
                    return Loc.T(possible ? "prompt.generator.fill" : "prompt.generator.need", state, def.a);
                case EntityKind.FuseBox:
                    if (state >= def.a)
                    {
                        possible = false;
                        return Loc.T("prompt.fuse.done");
                    }
                    possible = player.bag.Has(Item.Fuse);
                    hold = 1f;
                    return Loc.T(possible ? "prompt.fuse.put" : "prompt.fuse.need", state, def.a);
                case EntityKind.Valve:
                    hold = 1.2f;
                    return Loc.T("prompt.valve");
                case EntityKind.Breakers:
                    return Loc.T("prompt.breakers");
                case EntityKind.Pump:
                    return Loc.T("prompt.pump");
                case EntityKind.FakeExit:
                    hold = 0.6f;
                    return Loc.T("prompt.exit");
                case EntityKind.Bell:
                    return Loc.T("prompt.bell");
                default:
                    hold = def.kind == EntityKind.Console || def.kind == EntityKind.Station ? 1f : 0f;
                    string key = string.IsNullOrEmpty(def.text) ? "prompt.use" : "use." + def.text;
                    return Loc.T(key);
            }
        }

        public override void Use(LocalPlayer player)
        {
            switch (def.kind)
            {
                case EntityKind.Breakers when def.a != 1:
                case EntityKind.Pump:
                    Game.I.ui.OpenPanel(this);
                    return;
                case EntityKind.Ledger:
                    Game.I.ui.Read(def.text);
                    break;
            }
            Net.Interact(def.id);
        }
    }
}
