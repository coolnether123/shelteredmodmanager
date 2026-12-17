using System;
using System.Collections.Generic;
using ModAPI.InputServices;
using ShelteredAPI.UI.Spine;
using UnityEngine;

namespace ShelteredAPI.UI
{
    /// <summary>Controller support for NGUI menus. Attach once to the root of a modal window.</summary>
    public sealed class ShelteredMenu : MonoBehaviour
    {
        private static readonly List<ShelteredMenu> stack = new List<ShelteredMenu>();
        private static int consumed = -1;
        private Action back;
        private BoxCollider focus;
        private MenuDirection held;
        private float repeat;
        private string draft = "";
        private int character;
        private Action<string> submit;
        private MenuAdjustment adjusting;
        private const string Alphabet = " abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,-+_#:/!?";

        public static bool Controller { get { return PlatformInput.InputMethod == PlatformInput.InputType.Gamepad; } }
        public static string PreviousPrompt { get { return "LB"; } }
        public static string NextPrompt { get { return "RB"; } }
        public static int PageDelta
        {
            get
            {
                if (!Controller) return 0;
                return MenuNavigation.Page(PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UITabLeft),
                    PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UITabRight));
            }
        }

        /// <summary>Expose a click target in a native panel or on the HUD. Registration follows its lifetime.</summary>
        public static void RegisterAction(GameObject target, string label, Action select)
        {
            if (select == null) throw new ArgumentNullException("select");
            var item = target.GetComponent<MenuAction>() ?? target.AddComponent<MenuAction>();
            item.Label = label;
            item.Select = select;
        }

        internal static float Scroll(Component source)
        {
            if (!Controller || Top == null || Top.submit != null || !source.transform.IsChildOf(Top.transform)) return 0;
            return PlatformInput.GetAxis(PlatformInput.InputAxis.CameraVertical) * Time.unscaledDeltaTime * 6;
        }

        public static ShelteredMenu Attach(GameObject root, Action onBack)
        {
            if (onBack == null) throw new ArgumentNullException("onBack");
            var menu = root.GetComponent<ShelteredMenu>() ?? root.AddComponent<ShelteredMenu>();
            menu.back = onBack;
            menu.enabled = true;
            return menu;
        }

        private MessageBox coveredBox;

        private void OnEnable()
        {
            useGUILayout = false;
            coveredBox = UIPanelManager.instance == null ? null : UIPanelManager.instance.GetTopPanel() as MessageBox;
            stack.Add(this);
            consumed = Time.frameCount;
        }
        private void OnDisable()
        {
            stack.Remove(this);
            submit = null;
            adjusting = null;
            if (Controller) consumed = Time.frameCount;
        }

        private static ShelteredMenu Top
        {
            get
            {
                if (stack.Count == 0) return null;
                for (int i = stack.Count - 1; i >= 0; --i)
                {
                    var menu = stack[i];
                    if (menu == null || !menu.enabled || !menu.gameObject.activeInHierarchy) continue;
                    // A new confirmation owns A/B. A box underneath this overlay does not.
                    var box = UIPanelManager.instance == null ? null : UIPanelManager.instance.GetTopPanel() as MessageBox;
                    return box != null && box != menu.coveredBox ? null : menu;
                }
                return null;
            }
        }

        internal static bool Blocking { get { return Controller && (Top != null || MenuAction.Active || consumed == Time.frameCount); } }

        public bool HasFocus
        {
            get { return Controller && Top == this && submit == null && adjusting == null && consumed != Time.frameCount; }
        }

        internal static bool OwnsPage(GameObject root)
        {
            return !Controller || (Top != null && Top.gameObject == root && Top.HasFocus);
        }

        public GameObject Focused { get { return focus == null ? null : focus.gameObject; } }

        private static bool Actionable(BoxCollider box)
        {
            if (!box.enabled || !box.gameObject.activeInHierarchy || box.name.EndsWith("Blocker") || box.name == "DarkOverlay") return false;
            var button = box.GetComponent<UIButton>();
            if (button != null && !button.isEnabled) return false;
            var listener = box.GetComponent<UIEventListener>();
            return box.GetComponent<MenuAdjustment>() != null || box.GetComponent<UIInput>() != null || box.GetComponent<MenuText>() != null ||
                (listener != null && listener.enabled && listener.onClick != null) ||
                (button != null && button.onClick != null && button.onClick.Count > 0);
        }

        private MenuDirection ReadDirection()
        {
            MenuDirection next = MenuNavigation.Direction(PlatformInput.GetAxis(PlatformInput.MenuInputAxis.UIhorizontal),
                PlatformInput.GetAxis(PlatformInput.MenuInputAxis.UIvertical));
            if (held == next && Time.unscaledTime < repeat) return MenuDirection.None;
            repeat = Time.unscaledTime + (held == next ? 0.16f : 0.4f);
            held = next;
            return next;
        }

        private void LateUpdate()
        {
            if (!Controller || Top != this || consumed == Time.frameCount || back == null) return;
            if (KeybindCaptureListener.ShouldBlockEscapeClose()) return;
            if (PlatformInput.GetButtonUp(PlatformInput.MenuInputButton.UIcancel))
            {
                consumed = Time.frameCount;
                if (adjusting != null) adjusting = null;
                else if (submit != null) submit = null;
                else
                {
                    try { back(); }
                    catch
                    {
                        // A third-party close handler must not leave a permanent input blocker.
                        if (this != null) gameObject.SetActive(false);
                        throw;
                    }
                }
                return;
            }

            MenuDirection direction = ReadDirection();
            bool accept = PlatformInput.GetButtonUp(PlatformInput.MenuInputButton.UIselect);
            if (adjusting != null)
            {
                if (accept) adjusting = null;
                else if (direction != MenuDirection.None)
                    adjusting.Change(direction == MenuDirection.Left ? -1 : direction == MenuDirection.Right ? 1 : 0,
                        direction == MenuDirection.Down ? -1 : direction == MenuDirection.Up ? 1 : 0);
                return;
            }
            if (submit != null)
            {
                Edit(direction, accept);
                return;
            }

            bool cycle = PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UIextra2);
            if (focus == null || !Actionable(focus) || direction != MenuDirection.None || cycle || accept)
                Move(direction, cycle);
            if (focus == null || !accept) return;
            consumed = Time.frameCount;
            adjusting = focus.GetComponent<MenuAdjustment>();
            if (adjusting != null) return;
            UIInput input = focus.GetComponent<UIInput>();
            MenuText text = focus.GetComponent<MenuText>();
            if (text != null)
            {
                draft = text.Read() ?? "";
                submit = text.Write;
            }
            else if (input != null)
            {
                draft = input.value ?? "";
                submit = value => { input.value = value; input.Submit(); };
            }
            else focus.gameObject.SendMessage("OnClick", SendMessageOptions.DontRequireReceiver);
        }

        private void Move(MenuDirection direction, bool cycle)
        {
            var graph = new FocusGraph<BoxCollider>();
            var items = new List<BoxCollider>();
            foreach (var box in GetComponentsInChildren<BoxCollider>())
            {
                if (!Actionable(box)) continue;
                Vector3 point = transform.InverseTransformPoint(box.transform.TransformPoint(box.center));
                graph.Add(box, Mathf.Round(point.x), Mathf.Round(point.y));
                items.Add(box);
            }
            if (cycle && items.Count != 0)
                focus = items[(items.IndexOf(focus) + 1) % items.Count];
            else focus = graph.Move(focus, direction);
        }

        private void Edit(MenuDirection direction, bool accept)
        {
            if (direction == MenuDirection.Left || direction == MenuDirection.Down) character--;
            if (direction == MenuDirection.Right || direction == MenuDirection.Up) character++;
            character = (character + Alphabet.Length) % Alphabet.Length;
            if (accept) draft += Alphabet[character];
            if (PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UIextra1) && draft.Length > 0)
                draft = draft.Substring(0, draft.Length - 1);
            if (PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UIextra2))
            {
                Action<string> apply = submit;
                submit = null;
                apply(draft);
            }
        }

        private void OnGUI()
        {
            if (!Controller || Top != this || Event.current.type != EventType.Repaint) return;
            if (focus != null) Outline(focus);
            string hint = adjusting != null ? "Arrows Adjust    A or B Done" :
                submit == null ? "A Select    B Back    Y Next control    LB/RB Page    Right stick Scroll" :
                draft + "   [" + Alphabet[character] + "]    A Add    X Delete    Y Apply    B Cancel";
            GUI.Box(new Rect(0, Screen.height - 28, Screen.width, 28), hint);
        }

        internal static void Outline(BoxCollider box)
        {
            if (box == null) return;
            var camera = NGUITools.FindCameraForLayer(box.gameObject.layer);
            if (camera == null) return;
            Vector3 min = camera.WorldToScreenPoint(box.transform.TransformPoint(box.center - box.size * 0.5f));
            Vector3 max = camera.WorldToScreenPoint(box.transform.TransformPoint(box.center + box.size * 0.5f));
            float x = min.x - 3, y = Screen.height - max.y - 3, w = max.x - min.x + 6, h = max.y - min.y + 6;
            Color old = GUI.color;
            GUI.color = Color.cyan;
            GUI.DrawTexture(new Rect(x,y,w,3), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x,y+h-3,w,3), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x,y,3,h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x+w-3,y,3,h), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }

    internal sealed class MenuAdjustment : MonoBehaviour
    {
        internal Action<int, int> Change;
    }

    internal sealed class MenuText : MonoBehaviour
    {
        internal Func<string> Read;
        internal Action<string> Write;
    }
}
