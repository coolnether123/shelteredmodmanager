using UnityEngine;

using ShelteredAPI.UI;

namespace ShelteredAPI.Saves.Paging
{
    internal sealed class SlotMenuLink : MonoBehaviour
    {
        private GameObject slot;

        private void Awake() { useGUILayout = false; }

        internal static void Bind(SaveSlotButton button, GameObject icon)
        {
            var slotNav = button.GetComponent<UIKeyNavigation>();
            if (slotNav == null) slotNav = button.gameObject.AddComponent<UIKeyNavigation>();
            slotNav.onLeft = icon;
            Connect(icon, button.gameObject).onRight = button.gameObject;
        }

        private static UIKeyNavigation Connect(GameObject target, GameObject slot)
        {
            var link = target.GetComponent<SlotMenuLink>() ?? target.AddComponent<SlotMenuLink>();
            link.slot = slot;
            var nav = target.GetComponent<UIKeyNavigation>() ?? target.AddComponent<UIKeyNavigation>();
            nav.constraint = UIKeyNavigation.Constraint.Explicit;
            return nav;
        }

        internal static void Archive(SaveSlotButton button, GameObject archive)
        {
            var slotNav = button.GetComponent<UIKeyNavigation>();
            if (slotNav == null || slotNav.onLeft == null) return;
            var icon = slotNav.onLeft;
            var link = icon.GetComponent<SlotMenuLink>();
            if (link == null || link.slot != button.gameObject) return;
            var nav = icon.GetComponent<UIKeyNavigation>();
            if (nav == null) return;
            nav.onLeft = archive;
            Connect(archive, button.gameObject).onRight = icon;
        }

        internal static void ReturnToSlot()
        {
            var selected = UICamera.selectedObject;
            if (selected == null) return;
            var link = selected.GetComponent<SlotMenuLink>();
            if (link != null) UICamera.selectedObject = link.slot;
        }

        private void OnGUI()
        {
            if (ShelteredMenu.Controller && !ShelteredMenu.Blocking && UICamera.selectedObject == gameObject &&
                Event.current.type == EventType.Repaint)
                ShelteredMenu.Outline(GetComponent<BoxCollider>());
        }
    }
}
