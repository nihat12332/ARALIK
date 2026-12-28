using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Aralik
{
    /// <summary>All input actions. Built in code so that every binding can be listed and changed in the settings.</summary>
    public static class Controls
    {
        public static InputActionMap Map { get; private set; }
        public static InputAction Move, Look, Jump, Sprint, Crouch, Interact, Torch, Reload, Use, Drop, Throw, Mark, Bag, Journal, Talk,
            Radio, Pause, NextSlot, PreviousSlot, Chat;
        public static readonly InputAction[] Slots = new InputAction[8];
        public static readonly List<InputAction> Rebindable = new List<InputAction>();

        public static void Init()
        {
            if (Map != null)
            {
                return;
            }
            Map = new InputActionMap("Game");
            Move = Map.AddAction("move", InputActionType.Value);
            Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            Move.AddBinding("<Gamepad>/leftStick");
            Look = Map.AddAction("look", InputActionType.Value);
            Look.AddBinding("<Mouse>/delta").WithProcessor("scaleVector2(x=0.05,y=0.05)");
            Look.AddBinding("<Gamepad>/rightStick").WithProcessor("scaleVector2(x=2.2,y=2.2)");
            Interact = Button("interact", "<Keyboard>/e", "<Gamepad>/buttonWest");
            Sprint = Button("sprint", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
            Crouch = Button("crouch", "<Keyboard>/leftCtrl", "<Gamepad>/buttonEast");
            Jump = Button("jump", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            Torch = Button("torch", "<Keyboard>/f", "<Gamepad>/dpad/up");
            Reload = Button("reload", "<Keyboard>/r", "<Gamepad>/dpad/down");
            Use = Button("use", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            Throw = Button("throw", "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
            Drop = Button("drop", "<Keyboard>/g", "<Gamepad>/dpad/left");
            Mark = Button("mark", "<Mouse>/middleButton", "<Gamepad>/rightStickPress");
            Bag = Button("bag", "<Keyboard>/tab", "<Gamepad>/buttonNorth");
            Journal = Button("journal", "<Keyboard>/j", "<Gamepad>/dpad/right");
            Talk = Button("talk", "<Keyboard>/v", "<Gamepad>/leftShoulder");
            Radio = Button("radio", "<Keyboard>/b", "<Gamepad>/rightShoulder");
            Chat = Button("chat", "<Keyboard>/enter", null);
            Pause = Map.AddAction("pause", InputActionType.Button);
            Pause.AddBinding("<Keyboard>/escape");
            Pause.AddBinding("<Gamepad>/start");
            NextSlot = Map.AddAction("next", InputActionType.Button);
            NextSlot.AddBinding("<Mouse>/scroll/down");
            PreviousSlot = Map.AddAction("previous", InputActionType.Button);
            PreviousSlot.AddBinding("<Mouse>/scroll/up");
            for (int i = 0; i < Slots.Length; i++)
            {
                Slots[i] = Map.AddAction("slot" + (i + 1), InputActionType.Button, "<Keyboard>/" + (i + 1));
            }
            if (!string.IsNullOrEmpty(Settings.Data.bindings))
            {
                try
                {
                    Map.LoadBindingOverridesFromJson(Settings.Data.bindings);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("bindings ignored: " + e.Message);
                }
            }
            Map.Enable();
        }

        static InputAction Button(string name, string key, string pad)
        {
            InputAction action = Map.AddAction(name, InputActionType.Button);
            action.AddBinding(key);
            if (pad != null)
            {
                action.AddBinding(pad);
            }
            Rebindable.Add(action);
            return action;
        }

        public static string Name(InputAction action, int binding = 0)
        {
            string text = action.GetBindingDisplayString(binding, InputBinding.DisplayStringOptions.DontIncludeInteractions);
            return string.IsNullOrEmpty(text) ? "-" : text.ToUpperInvariant();
        }

        public struct Entry
        {
            public InputAction action;
            public int binding;
            public string key;
        }

        /// <summary>Every binding the player may change: four movement keys and all keyboard or mouse buttons.</summary>
        public static List<Entry> Entries()
        {
            var list = new List<Entry>();
            for (int i = 0; i < Move.bindings.Count; i++)
            {
                if (Move.bindings[i].isPartOfComposite)
                {
                    list.Add(new Entry { action = Move, binding = i, key = "key.move." + Move.bindings[i].name.ToLowerInvariant() });
                }
            }
            foreach (InputAction action in Rebindable)
            {
                list.Add(new Entry { action = action, binding = 0, key = "key." + action.name });
            }
            return list;
        }

        static InputActionRebindingExtensions.RebindingOperation operation;

        public static void Rebind(Entry entry, Action done)
        {
            operation?.Cancel();
            Map.Disable();
            operation = entry.action.PerformInteractiveRebinding(entry.binding)
                .WithControlsExcluding("<Mouse>/position").WithControlsExcluding("<Mouse>/delta").WithControlsExcluding("<Gamepad>")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(_ => Finish(entry, done))
                .OnCancel(_ => Finish(entry, done))
                .Start();
        }

        static void Finish(Entry entry, Action done)
        {
            operation?.Dispose();
            operation = null;
            // the same key can only do one thing
            string path = entry.action.bindings[entry.binding].effectivePath;
            foreach (Entry other in Entries())
            {
                if ((other.action != entry.action || other.binding != entry.binding)
                    && other.action.bindings[other.binding].effectivePath == path)
                {
                    other.action.ApplyBindingOverride(other.binding, "");
                }
            }
            Settings.Data.bindings = Map.SaveBindingOverridesAsJson();
            Map.Enable();
            done?.Invoke();
        }

        public static void ResetBindings()
        {
            Map.RemoveAllBindingOverrides();
            Settings.Data.bindings = "";
        }
    }
}
