using System;
using System.Collections.Generic;

namespace ModAPI.InputServices
{
    public enum MenuButton { Accept, Back, Previous, Next }
    public enum MenuDirection { None, Up, Down, Left, Right }

    public static class MenuNavigation
    {
        public static string Prompt(MenuButton button)
        {
            switch (button)
            {
                case MenuButton.Accept: return "A";
                case MenuButton.Back: return "B";
                case MenuButton.Previous: return "LB";
                case MenuButton.Next: return "RB";
                default: throw new ArgumentOutOfRangeException("button");
            }
        }

        public static int Page(bool previous, bool next)
        {
            return previous == next ? 0 : previous ? -1 : 1;
        }

        public static MenuDirection Direction(float horizontal, float vertical)
        {
            if (Math.Max(Math.Abs(horizontal), Math.Abs(vertical)) < 0.5f) return MenuDirection.None;
            if (Math.Abs(horizontal) > Math.Abs(vertical))
                return horizontal < 0 ? MenuDirection.Left : MenuDirection.Right;
            return vertical < 0 ? MenuDirection.Down : MenuDirection.Up;
        }
    }

    // Coordinates are screen space, with positive Y pointing up.
    public sealed class FocusGraph<T>
    {
        private struct Node { public T Item; public float X, Y; }
        private readonly List<Node> nodes = new List<Node>();
        public void Add(T item, float x, float y)
        {
            nodes.Add(new Node { Item = item, X = x, Y = y });
        }

        public T Move(T current, MenuDirection direction)
        {
            int index = nodes.FindIndex(n => EqualityComparer<T>.Default.Equals(n.Item, current));
            if (index < 0) return nodes.Count == 0 ? default(T) : nodes[0].Item;
            if (direction == MenuDirection.None) return current;
            bool vertical = direction == MenuDirection.Up || direction == MenuDirection.Down;
            float sign = direction == MenuDirection.Down || direction == MenuDirection.Left ? -1 : 1;
            float best = float.MaxValue;
            T result = current;
            for (int i = 0; i < nodes.Count; i++)
            {
                float dx = nodes[i].X - nodes[index].X;
                float dy = nodes[i].Y - nodes[index].Y;
                float forward = sign * (vertical ? dy : dx);
                if (forward <= 0) continue;
                float across = Math.Abs(vertical ? dx : dy);
                float score = forward + across * 2;
                if (score >= best) continue;
                best = score;
                result = nodes[i].Item;
            }
            return result;
        }
    }
}
