using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // Carrying the strip somewhere else, and putting its icons in another order. Up and down with an icon sorts; everything else carries.
    // Where it was put is kept in relation to the window, so it goes on following it.
    public partial class TeamStrip
    {
        int drag; Native.POINT from; int offX, offY, slot; SpaceItem grabbed; bool stale; FrameworkElement grip; readonly List<Border> cells = new List<Border>(); // drag: 1 pressed, 2 carried, 3 sorting

        void Drags()
        {
            PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2 && grip != null && grip.IsMouseOver) { e.Handled = true; drag = 0; if (light) { Store.C.LightX = -1; Store.C.LightScreen = null; Store.Save(); LayLight(); } else if (Store.C.StripFree) { Store.C.StripFree = false; Store.Save(); if (There(cur)) Lay(true); } return; }
                Native.RECT r; Native.GetWindowRect(hwnd, out r); Native.GetCursorPos(out from); offX = from.X - r.L; offY = from.Y - r.T; drag = 1;
                var c = cells.FirstOrDefault(x => x.IsMouseOver); grabbed = c == null ? null : (SpaceItem)c.Tag; Mouse.Capture(this, CaptureMode.SubTree); // at once: a quick hand has left the narrow strip before the first move is reported. The icons still hear their clicks
            };
            PreviewMouseMove += (s, e) => { if (drag == 0) return; if (e.LeftButton != MouseButtonState.Pressed) { Drop(); return; } Drag(); };
            PreviewMouseLeftButtonUp += (s, e) => { if (drag > 1) e.Handled = true; Drop(); };
            LostMouseCapture += (s, e) => { if (e.OriginalSource == this) Drop(); };
        }

        double Factor { get { return PanelWindow.ScaleAtScreen(Here.WorkingArea) * PanelWindow.StripBy; } }

        void Drag()
        {
            if (!light && !There(cur)) { Drop(); return; }
            Native.POINT c; Native.GetCursorPos(out c); double k = Factor; int dx = c.X - from.X, dy = c.Y - from.Y;
            if (drag == 1)
            {
                if (Math.Abs(dx) <= 4 * k && Math.Abs(dy) <= 4 * k) return;
                if (grabbed != null && cells.Count > 1 && Math.Abs(dy) >= Math.Abs(dx))
                {
                    slot = cells.FindIndex(x => x.Tag == grabbed); foreach (var x in cells) x.RenderTransform = new TranslateTransform();
                    Panel.SetZIndex(cells[slot], 1); cells[slot].Opacity = 0.85; drag = 3;
                }
                else Lift(k);

            }
            if (drag == 3)
            {
                if (Math.Abs(dx) > 28 * k) { Lift(k); return; } // pulled out of the row: all of it comes along
                int own = cells.FindIndex(x => x.Tag == grabbed); double y = Math.Max(-own * Cell, Math.Min((cells.Count - 1 - own) * Cell, dy / k)); ((TranslateTransform)cells[own].RenderTransform).Y = y;
                int now = own + (int)Math.Round(y / Cell); if (now == slot) return; slot = now;
                for (int n = 0; n < cells.Count; n++)
                {
                    if (n == own) continue; double to = n > own && n <= slot ? -Cell : n < own && n >= slot ? Cell : 0; var t = (TranslateTransform)cells[n].RenderTransform;
                    if (Store.C.NoMotion) t.Y = to; else t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                }
                return;
            }
            Put(c.X - offX, c.Y - offY, k, false);
        }

        // From beside the window it becomes a short strip of its own, under the mouse where it was taken.
        void Lift(double k)
        {
            int w = (int)Math.Round(Wide * k), tall = (int)(Need * k); if (place == 1) offX -= (int)Math.Round(Under * k); offX = Math.Max(4, Math.Min(w - 4, offX)); offY = Math.Max(4, Math.Min(tall - 4, offY));
            drag = 0; place = 3; Fill(); drag = 2; Native.POINT c; Native.GetCursorPos(out c); Put(c.X - offX, c.Y - offY, k, true);
        }

        void Put(int x, int y, double k, bool order)
        {
            var a = Here.WorkingArea; int w = (int)Math.Round(Wide * k), tall = (int)(Need * k); x = Math.Max(a.Left, Math.Min(a.Right - w, x)); y = Math.Max(a.Top, Math.Min(a.Bottom - tall, y));
            if (light) { Screens.Fit(this, hwnd, k); Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, w, tall, 0x10); }
            else if (order) { Native.SetWindowPos(hwnd, new IntPtr(-1), x, y, w, tall, 0x10); Native.SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, 0x13); }
            else Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, w, tall, 0x14);
        }

        void Drop()
        {
            int was = drag; drag = 0; if (Mouse.Captured == this) Mouse.Capture(null); if (was < 2) return; bool redo = stale; stale = false; if (gone) return;
            if (was == 3)
            {
                int own = Team.Items.IndexOf(grabbed);
                if (own >= 0 && own != slot && slot < Team.Items.Count) { var l = new List<SpaceItem>(Team.Items); l.RemoveAt(own); l.Insert(slot, grabbed); Team.Items = l; Store.Save(); } // a new list: others may be going through the old one
                Fill(); return;
            }
            if (light) { KeepLight(); if (redo) Fill(); return; }
            if (!There(cur)) { place = -1; Fill(); Check(); return; }
            var c = Store.C; Native.RECT r; Native.GetWindowRect(hwnd, out r); var b = Scanner.Seen(cur); double k = Factor; int w = r.R - r.L, tall = r.B - r.T, room = Math.Max(0, b.B - b.T - tall);
            // Back at its usual place it is a part of the window again.
            c.StripFree = false; int x, y; Usual(b, k, out x, out y); bool home = Math.Abs(r.L - x) <= 10 * k && Math.Abs(r.T - y) <= 14 * k;
            if (!home)
            {
                c.StripFree = true; c.StripRight = r.L + r.R > b.L + b.R; c.StripX = (c.StripRight ? r.R - b.R : r.L - b.L) / k;
                double part = room == 0 ? 0 : Math.Max(0, Math.Min(1, (r.T - b.T) / (double)room)); c.StripY = part; c.StripMore = (r.T - b.T - part * room) / k;
            }
            Store.Save(); if (redo || home) { place = -1; } Lay(true);
        }

        // Left or right of the window, or on one that leaves no room.
        int Usual(Native.RECT b, double k, out int x, out int y)
        {
            var a = Here.WorkingArea; int w = (int)Math.Round(Wide * k), under = (int)Math.Round(Under * k), now = IsZoomed(cur) ? 2 : b.L - w >= a.Left ? 0 : b.R + w <= a.Right ? 1 : 2;
            if (now == 2) { x = owner.OnLeft ? a.Right - w - (int)(4 * k) : a.Left + (int)(4 * k); y = a.Top + (a.Height - (int)(Need * k)) / 2; } else { x = now == 0 ? b.L - w : b.R - under; y = b.T; }
            return now;
        }
        void Kept(Native.RECT b, double k, out int x, out int y)
        {
            var c = Store.C; var a = Here.WorkingArea; int w = (int)Math.Round(Wide * k), tall = (int)(Need * k), room = Math.Max(0, b.B - b.T - tall);
            x = (int)Math.Round(c.StripRight ? b.R + c.StripX * k - w : b.L + c.StripX * k); y = (int)Math.Round(b.T + c.StripY * room + c.StripMore * k);
            x = Math.Max(a.Left, Math.Min(a.Right - w, x)); y = Math.Max(a.Top, Math.Min(a.Bottom - tall, y));
        }
    }
}
