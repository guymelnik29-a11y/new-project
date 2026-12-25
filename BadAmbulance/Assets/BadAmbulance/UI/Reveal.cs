using System;
using UnityEngine.UIElements;

namespace BadAmbulance.UI
{
    /// <summary>
    /// Shows and hides an element with the transition written in USS for its "is-out" class,
    /// and takes it out of the layout once it is hidden.
    /// </summary>
    internal sealed class Reveal
    {
        const long NextFrame = 20, AfterFade = 260; // milliseconds

        readonly VisualElement element;
        readonly Action shown;
        readonly IVisualElementScheduledItem enter, leave;

        public bool On { get; private set; }

        /// <param name="shown">Called when the element is on the screen and can take the keyboard focus.</param>
        public Reveal(VisualElement element, Action shown = null)
        {
            this.element = element;
            this.shown = shown;
            element.AddToClassList("is-out");
            element.AddToClassList("is-gone");
            enter = element.schedule.Execute(Enter);
            enter.Pause();
            leave = element.schedule.Execute(Leave);
            leave.Pause();
        }

        public void Set(bool on)
        {
            if (on == On) return;
            On = on;
            if (on)
            {
                leave.Pause();
                element.RemoveFromClassList("is-gone");
                enter.ExecuteLater(NextFrame); // it must be laid out once as "is-out" for the transition to start from there
            }
            else
            {
                enter.Pause();
                element.AddToClassList("is-out");
                leave.ExecuteLater(AfterFade);
            }
        }

        void Enter()
        {
            element.RemoveFromClassList("is-out");
            shown?.Invoke();
        }

        void Leave() => element.AddToClassList("is-gone");
    }
}
