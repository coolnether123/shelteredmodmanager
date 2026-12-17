using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;
using ModAPI.InputActions;
using ShelteredAPI.Input;
using ShelteredAPI.Debugging;
using UnityEngine;


using ShelteredAPI.UI;

namespace ShelteredAPI.Harmony
{
    /// <summary>
    /// Routes vanilla PC input polling through ModAPI keybindings and Sheltered-specific pointer axis routing.
    /// </summary>
    [PatchPolicy(PatchDomain.Input, "ShelteredPlatformInputBridge",
        TargetBehavior = "Vanilla input polling bridge through ModAPI-managed keybindings",
        FailureMode = "Configured keybindings do not override vanilla PC input correctly.",
        RollbackStrategy = "Disable the Input patch domain or remove the Sheltered platform input bridge.",
        StartupTiming = PatchStartupTiming.MenuCritical)]
    internal static class PlatformInputKeybindPatches
    {
        // Keep the six controller hooks out of mouse startup and remove only our
        // hooks when the player switches back in Settings.
        private const string ControllerOwner = "ShelteredModManager.ShelteredAPI.Controller";
        private static HarmonyLib.Harmony controllerHooks;

        [HarmonyPatch(typeof(PlatformInput), "UpdateInputMethod")]
        [HarmonyPostfix]
        private static void UpdateControllerHooks()
        {
            if (ShelteredMenu.Controller == (controllerHooks != null)) return;
            try
            {
                if (!ShelteredMenu.Controller)
                {
                    RemoveControllerHooks();
                    return;
                }

                controllerHooks = new HarmonyLib.Harmony(ControllerOwner);
                var bridge = typeof(PlatformInputKeybindPatches);
                var xbox = typeof(PlatformInput_XBoxOne);
                var button = new[] { typeof(PlatformInput.InputButton) };
                controllerHooks.Patch(AccessTools.Method(typeof(UICamera), "ProcessOthers"),
                    prefix: new HarmonyMethod(bridge, nameof(RouteMenuInput)));
                controllerHooks.Patch(AccessTools.Method(typeof(UIPanelManager), "Update"),
                    prefix: new HarmonyMethod(bridge, nameof(RoutePanelInput)));
                controllerHooks.Patch(AccessTools.Method(xbox, "GetButtonDown", button),
                    prefix: new HarmonyMethod(bridge, nameof(BlockGameGetButtonDown)));
                controllerHooks.Patch(AccessTools.Method(xbox, "GetButtonUp", button),
                    prefix: new HarmonyMethod(bridge, nameof(BlockGameGetButtonUp)));
                controllerHooks.Patch(AccessTools.Method(xbox, "GetButtonHeld", button),
                    prefix: new HarmonyMethod(bridge, nameof(BlockGameGetButtonHeld)));
                controllerHooks.Patch(AccessTools.Method(xbox, "GetInputAxis", new[] { typeof(PlatformInput.MenuInputAxis) }),
                    postfix: new HarmonyMethod(bridge, nameof(MenuDirections)));
            }
            catch (System.Exception error)
            {
                MMLog.WriteError("Could not enable controller navigation: " + error);
                RemoveControllerHooks();
            }
        }

        private static void RemoveControllerHooks()
        {
            if (controllerHooks == null) return;
            try
            {
                controllerHooks.UnpatchAll(ControllerOwner);
                controllerHooks = null;
            }
            catch (System.Exception error)
            {
                MMLog.WriteError("Could not remove controller navigation hooks: " + error);
            }
        }

        private static bool RouteMenuInput() { return !ShelteredMenu.Blocking; }

        private static bool RoutePanelInput() { return !ShelteredMenu.Blocking; }

        private static bool BlockGameGetButtonDown(PlatformInput.InputButton button)
        {
            return !ShelteredMenu.Blocking && !(button == PlatformInput.InputButton.Focus &&
                ShelteredMenu.Controller && MenuAction.ClaimsStick());
        }

        private static bool BlockGameGetButtonUp() { return !ShelteredMenu.Blocking; }

        private static bool BlockGameGetButtonHeld() { return !ShelteredMenu.Blocking; }

        private static void MenuDirections(PlatformInput.MenuInputAxis axis, ref float __result, string ___activePadPrefix)
        {
            if (!ShelteredMenu.Controller || Mathf.Abs(__result) >= 0.5f) return;
            var owner = UIPanelManager.instance == null ? null : UIPanelManager.instance.GetTopPanel();
            if (!ShelteredMenu.Blocking && !(owner is MainMenu) && !(owner is SlotSelectionPanel) && !(owner is ScenarioSelectionPanel)) return;
            bool vertical = axis == PlatformInput.MenuInputAxis.UIvertical;
            if (!vertical && axis != PlatformInput.MenuInputAxis.UIhorizontal) return;
            if (!ShelteredMenu.Blocking && UnityEngine.Input.GetKey(vertical ? KeyCode.UpArrow : KeyCode.RightArrow)) __result = 1f;
            else if (!ShelteredMenu.Blocking && UnityEngine.Input.GetKey(vertical ? KeyCode.DownArrow : KeyCode.LeftArrow)) __result = -1f;
            else
            {
                float pad = UnityEngine.Input.GetAxisRaw(___activePadPrefix + (vertical ? "DPadVertical" : "DPadHorizontal"));
                if (Mathf.Abs(pad) >= 0.5f) __result = pad;
                else
                {
                    float stick = PlatformInput.GetAxisRaw(vertical ? PlatformInput.InputAxis.CursorVertical : PlatformInput.InputAxis.CursorHorizontal);
                    if (Mathf.Abs(stick) >= 0.5f) __result = stick;
                }
            }
        }

        private const float AxisEpsilon = 0.001f;
        private const float FullUiMinX = -10000f;
        private const float FullUiMaxX = 10000f;
        private static bool _loggedInputHook;
        private static bool _loggedMenuHook;
        private static bool _loggedTouchMapHook;

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonDown", new System.Type[] { typeof(PlatformInput.InputButton) })]
        [HarmonyPrefix]
        private static bool InputButtonDownPrefix(PlatformInput.InputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveInputButton(button, KeyState.Down, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonUp", new System.Type[] { typeof(PlatformInput.InputButton) })]
        [HarmonyPrefix]
        private static bool InputButtonUpPrefix(PlatformInput.InputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveInputButton(button, KeyState.Up, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonHeld", new System.Type[] { typeof(PlatformInput.InputButton) })]
        [HarmonyPrefix]
        private static bool InputButtonHeldPrefix(PlatformInput.InputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveInputButton(button, KeyState.Held, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonDown", new System.Type[] { typeof(PlatformInput.MenuInputButton) })]
        [HarmonyPrefix]
        private static bool MenuButtonDownPrefix(PlatformInput.MenuInputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveMenuButton(button, KeyState.Down, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonUp", new System.Type[] { typeof(PlatformInput.MenuInputButton) })]
        [HarmonyPrefix]
        private static bool MenuButtonUpPrefix(PlatformInput.MenuInputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveMenuButton(button, KeyState.Up, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetButtonHeld", new System.Type[] { typeof(PlatformInput.MenuInputButton) })]
        [HarmonyPrefix]
        private static bool MenuButtonHeldPrefix(PlatformInput.MenuInputButton button, ref bool __result)
        {
            if (TrySuppressButton(ref __result))
                return false;

            return !TryResolveMenuButton(button, KeyState.Held, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetAnyInput")]
        [HarmonyPostfix]
        private static void GetAnyInputPostfix(ref bool __result)
        {
            if (OverlayInputCaptureRuntime.ShouldSuppressAnyInput())
            {
                __result = false;
                return;
            }

            if (__result) return;
            if (ShelteredVanillaInputActions.IsAnyMappedKeyDown())
            {
                __result = true;
                return;
            }

            if (ShelteredTouchpadInputRouter.IsTouchDragHeld(FullUiMinX, FullUiMaxX))
            {
                __result = true;
                return;
            }

            __result =
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_CursorHorizontal")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_CursorVertical")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_CameraHorizontal")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_CameraVertical")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_InfoPaneScroll")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_UIhorizontal")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_UIvertical")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_MouseScroll")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_MouseX")) > AxisEpsilon ||
                Mathf.Abs(UnityEngine.Input.GetAxisRaw("PC_MouseY")) > AxisEpsilon;
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetInputAxis", new System.Type[] { typeof(PlatformInput.MenuInputAxis) })]
        [HarmonyPrefix]
        private static bool MenuAxisPrefix(PlatformInput.MenuInputAxis axis, ref float __result)
        {
            if (TrySuppressAxis(ref __result))
                return false;

            return !TryResolveMenuAxis(axis, false, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetInputAxisRaw", new System.Type[] { typeof(PlatformInput.MenuInputAxis) })]
        [HarmonyPrefix]
        private static bool MenuAxisRawPrefix(PlatformInput.MenuInputAxis axis, ref float __result)
        {
            if (TrySuppressAxis(ref __result))
                return false;

            return !TryResolveMenuAxis(axis, true, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetInputAxis", new System.Type[] { typeof(PlatformInput.InputAxis) })]
        [HarmonyPrefix]
        private static bool InputAxisPrefix(PlatformInput.InputAxis axis, ref float __result)
        {
            if (TrySuppressAxis(ref __result))
                return false;

            return !TryResolveGameplayAxis(axis, false, ref __result);
        }

        [HarmonyPatch(typeof(PlatformInput_PC), "GetInputAxisRaw", new System.Type[] { typeof(PlatformInput.InputAxis) })]
        [HarmonyPrefix]
        private static bool InputAxisRawPrefix(PlatformInput.InputAxis axis, ref float __result)
        {
            if (TrySuppressAxis(ref __result))
                return false;

            return !TryResolveGameplayAxis(axis, true, ref __result);
        }

        private static bool TrySuppressButton(ref bool result)
        {
            if (!OverlayInputCaptureRuntime.ShouldSuppressAnyInput())
                return false;

            result = false;
            return true;
        }

        private static bool TrySuppressAxis(ref float result)
        {
            if (!OverlayInputCaptureRuntime.ShouldSuppressAnyInput())
                return false;

            result = 0f;
            return true;
        }

        private static bool TryResolveInputButton(PlatformInput.InputButton button, KeyState state, ref bool result)
        {
            if (ShelteredFeedbackInputEnabler.IsOverlayVisible)
            {
                result = false;
                return true;
            }

            InputBinding binding;
            if (!ShelteredVanillaInputActions.TryGetBinding(button, out binding))
                return false;

            if (!_loggedInputHook)
            {
                _loggedInputHook = true;
                MMLog.WriteDebug("[PlatformInputKeybindPatches] Gameplay input hook active.");
            }

            if (button == PlatformInput.InputButton.Action
                || button == PlatformInput.InputButton.Interact
                || button == PlatformInput.InputButton.GoHere)
            {
                result = Evaluate(binding, state) && UICamera.hoveredObject == null;
                return true;
            }

            result = Evaluate(binding, state);
            return true;
        }

        private static bool TryResolveMenuButton(PlatformInput.MenuInputButton button, KeyState state, ref bool result)
        {
            if (ShelteredFeedbackInputEnabler.IsOverlayVisible)
            {
                result = false;
                return true;
            }

            if (TryResolveTouchMapDrag(button, state, ref result))
                return true;

            InputBinding binding;
            if (!ShelteredVanillaInputActions.TryGetBinding(button, out binding))
                return false;

            if (!_loggedMenuHook)
            {
                _loggedMenuHook = true;
                MMLog.WriteDebug("[PlatformInputKeybindPatches] Menu input hook active.");
            }

            result = Evaluate(binding, state);
            return true;
        }

        private static bool TryResolveTouchMapDrag(PlatformInput.MenuInputButton button, KeyState state, ref bool result)
        {
            if (button != PlatformInput.MenuInputButton.UIdragMap)
                return false;

            switch (state)
            {
                case KeyState.Down:
                    result = ShelteredTouchpadInputRouter.IsTouchDragDown(FullUiMinX, FullUiMaxX);
                    break;
                case KeyState.Up:
                    result = ShelteredTouchpadInputRouter.IsTouchDragUp(FullUiMinX, FullUiMaxX);
                    break;
                default:
                    result = ShelteredTouchpadInputRouter.IsTouchDragHeld(FullUiMinX, FullUiMaxX);
                    break;
            }

            if (!result)
                return false;

            if (!_loggedTouchMapHook)
            {
                _loggedTouchMapHook = true;
                MMLog.WriteDebug("[PlatformInputKeybindPatches] Touch drag mapped to UIdragMap.");
            }

            return true;
        }

        private static bool TryResolveGameplayAxis(PlatformInput.InputAxis axis, bool raw, ref float result)
        {
            if (ShelteredFeedbackInputEnabler.IsOverlayVisible)
            {
                result = 0f;
                return true;
            }

            float resolved;
            if (!ShelteredTouchpadInputRouter.TryGetGameplayAxis(axis, raw, out resolved))
                return false;

            result = resolved;
            return true;
        }

        private static bool TryResolveMenuAxis(PlatformInput.MenuInputAxis axis, bool raw, ref float result)
        {
            if (ShelteredFeedbackInputEnabler.IsOverlayVisible)
            {
                result = 0f;
                return true;
            }

            float resolved;
            if (!ShelteredTouchpadInputRouter.TryGetMenuAxis(axis, raw, out resolved))
                return false;

            result = resolved;
            return true;
        }

        private static bool Evaluate(InputBinding binding, KeyState state)
        {
            switch (state)
            {
                case KeyState.Down:
                    return binding.IsDown();
                case KeyState.Up:
                    return binding.IsUp();
                default:
                    return binding.IsHeld();
            }
        }

        private enum KeyState
        {
            Down,
            Up,
            Held
        }
    }
}
