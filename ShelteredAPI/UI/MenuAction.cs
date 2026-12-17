using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShelteredAPI
{
    // Native panels keep their own navigation. The stick click enters a separate list
    // so that party selection, for example, can continue to use the bumpers.
    internal sealed class MenuAction : MonoBehaviour
    {
        internal string Label;
        internal Action Select;
        private static readonly List<MenuAction> items = new List<MenuAction>();
        private static MenuAction current;
        private static int released = -1;

        internal static bool Active { get { return current != null || released == Time.frameCount; } }

        private void OnEnable() { items.Add(this); }
        private void OnDisable()
        {
            items.Remove(this);
            if (current == this) Dismiss();
        }

        private static void Dismiss()
        {
            current = null;
            released = Time.frameCount;
        }

        private bool Available()
        {
            if (Select == null || UIPanelManager.instance == null) return false;
            var box = GetComponent<BoxCollider>();
            if (box != null && !box.enabled) return false;
            var owner = GetComponentInParent<BasePanel>();
            return owner == null ? UIPanelManager.instance.IsGameInputActive() :
                UIPanelManager.instance.GetTopPanel() == owner && owner.IsShowing();
        }

        private static MenuAction Next(MenuAction from)
        {
            int index = items.IndexOf(from);
            for (int n = 1; n <= items.Count; n++)
            {
                var item = items[(index + n) % items.Count];
                if (item.Available()) return item;
            }
            return null;
        }

        private void LateUpdate()
        {
            if (items[0] != this) return;
            if (!ShelteredMenu.Controller || (current != null && !current.Available()))
            {
                if (current != null) Dismiss();
                return;
            }
            if (current == null && ShelteredMenu.Blocking) return;
            if (PlatformInput.GetButtonDown(PlatformInput.MenuInputButton.UIextra3))
                current = Next(current);
            if (current == null) return;
            if (PlatformInput.GetButtonUp(PlatformInput.MenuInputButton.UIcancel)) Dismiss();
            else if (PlatformInput.GetButtonUp(PlatformInput.MenuInputButton.UIselect))
            {
                var action = current.Select;
                Dismiss();
                action();
            }
        }

        private void OnGUI()
        {
            if (items[0] != this || !ShelteredMenu.Controller || Event.current.type != EventType.Repaint) return;
            if (current == null && (ShelteredMenu.Blocking || Next(null) == null)) return;
            if (current != null) ShelteredMenu.Outline(current.GetComponent<BoxCollider>());
            GUI.Box(new Rect(0, Screen.height - 28, Screen.width, 28), current == null ?
                "RS Mod actions" : current.Label + "    RS Next    A Select    B Back");
        }
    }
}
