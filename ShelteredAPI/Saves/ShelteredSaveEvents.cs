namespace ShelteredAPI.Saves
{
    /// <summary>
    /// Stable mod-facing save lifecycle event facade.
    /// </summary>
    public static class ShelteredSaveEvents
    {
        /// <summary>Raised before a save attempt for the selected slot.</summary>
        public static event SaveEvent BeforeSave
        {
            add { Events.OnBeforeSave += value; }
            remove { Events.OnBeforeSave -= value; }
        }

        /// <summary>Raised after a successful expanded-slot save writes its XML.</summary>
        public static event SaveEvent AfterSave
        {
            add { Events.OnAfterSave += value; }
            remove { Events.OnAfterSave -= value; }
        }

        /// <summary>Raised before the selected slot is loaded.</summary>
        public static event LoadEvent BeforeLoad
        {
            add { Events.OnBeforeLoad += value; }
            remove { Events.OnBeforeLoad -= value; }
        }

        /// <summary>Raised after the selected slot finishes loading. Use this to react to an existing save.</summary>
        public static event LoadEvent AfterLoad
        {
            add { Events.OnAfterLoad += value; }
            remove { Events.OnAfterLoad -= value; }
        }

        /// <summary>Raised when the active save flow changes its displayed page.</summary>
        public static event PageChangedEvent PageChanged
        {
            add { Events.OnPageChanged += value; }
            remove { Events.OnPageChanged -= value; }
        }

        /// <summary>Raised when a pending save slot reservation changes.</summary>
        public static event ReservationChangedEvent ReservationChanged
        {
            add { Events.OnReservationChanged += value; }
            remove { Events.OnReservationChanged -= value; }
        }
    }
}
