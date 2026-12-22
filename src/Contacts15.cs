// Hallow Messages 1.5 - your phone's contacts in New message: a searchable list (by name or number) from Hallow Remote 1.36's msg-contacts,
// which Hallow Remote for Android 1.14 fills when asked (only with the phone's Contacts permission; Hallow Remote keeps them in its memory
// only, and so does this app - never on disk). Pick a contact (a contact with several numbers asks which), pick several for one group
// text, or type a number as before. Without the capability or the permission the list says why and typing a number still works.
//   msg-contacts [refresh|-] [offset] [count]  -> {contacts:[{id, name, starred, numbers:[{number, type, label?}], photo?}], total, offset,
//                                                 more, at, complete, pending}; msg-watch {kind:"contacts", ok, count} when the phone is done
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HallowMessages
{
    public class ContactNumber
    {
        public string Number, Type, Label;
        public string Kind { get { if (!string.IsNullOrWhiteSpace(Label)) return Label.Trim(); var t = (Type ?? "").Trim(); return t.Length == 0 || t == "custom" ? "Other" : t == "iphone" ? "iPhone" : char.ToUpperInvariant(t[0]) + t.Substring(1); } }
    }
    public class PhoneContact { public string Id, Name; public bool Starred; public byte[] Photo; public List<ContactNumber> Numbers = new List<ContactNumber>(); }
    // someone New message sends to (a contact's number, or a typed one)
    public class Recipient { public string Name, Number; public string Shown { get { return !string.IsNullOrWhiteSpace(Name) ? Name : Fmt.Number(Number); } } }

    public partial class RemoteLink
    {
        public Reply Contacts(bool refresh, int offset, int count) { return Ask("msg-contacts " + (refresh ? "refresh" : "-") + " " + offset + " " + count, 20000); }
    }

    public static partial class Parse
    {
        public static PhoneContact Contact(object o)
        {
            var d = J.Obj(o); if (d == null) return null;
            var c = new PhoneContact { Id = J.Str(d, "id"), Name = Fmt.Clean(J.Str(d, "name", "displayName")), Starred = J.Bool(d, "starred") ?? false, Photo = J.Base64(J.Str(d, "photo")) };
            if (c.Name != null && c.Name.Length > 100) c.Name = c.Name.Substring(0, 100);
            foreach (var x in J.Arr(J.Get(d, "numbers")).Take(10))
            {
                var n = J.Obj(x); var num = n != null ? J.Str(n, "number") : x as string;
                if (num == null || !Sms.ValidNumber(num) || c.Numbers.Any(e => e.Number == num.Trim())) continue;
                c.Numbers.Add(new ContactNumber { Number = num.Trim(), Type = n != null ? (J.Str(n, "type") ?? "").ToLowerInvariant() : "", Label = n != null ? Fmt.Clean(J.Str(n, "label")) : null });
            }
            if (c.Numbers.Count == 0) return null;
            if (string.IsNullOrWhiteSpace(c.Name)) c.Name = null;
            return c;
        }
    }

    public partial class Controller
    {
        public const int ContactsPage = 500, ContactsPages = 12, MaxPeople = 20;
        public List<PhoneContact> Contacts;            // null = none here yet (memory only)
        public bool ContactsLoading, ContactsPending; public string ContactsWhy; public DateTime? ContactsAt;
        public readonly List<Recipient> NewPeople = new List<Recipient>();   // New message's chosen people
        public PhoneContact Choosing;                   // a contact with several numbers: which one?
        int contactsSeq;

        // why the phone's contacts can't be shown (null = they can)
        public string ContactsBlocked()
        {
            if (!Ready) return "Not connected to your phone right now - type a number.";
            if (Status.ContactsV <= 0) return "Your phone's contacts show here with Hallow Remote 1.36 or newer on this PC - until then, type a number.";
            if (!Status.ContactsList) return "Your phone's contacts show here with Hallow Remote for Android 1.14 or newer on your phone - until then, type a number.";
            if (!Status.ContactsOn) return "Your phone hasn't allowed Contacts for Hallow Remote - allow it in Hallow Remote for Android (Settings > Messages on your PC), or type a number.";
            return null;
        }
        // the list from Hallow Remote, a page at a time (refresh: the phone sends it again)
        public void LoadContacts(bool refresh)
        {
            var why = ContactsBlocked(); ContactsWhy = why;
            if (why != null) { Fire(); return; }
            if (ContactsLoading && !refresh) return;
            ContactsLoading = true; var n = ++contactsSeq; Fire();
            Background(() =>
            {
                var all = new List<PhoneContact>(); string err = null; bool pending = false, complete = false; DateTime? at = null; int off = 0;
                for (int page = 0; page < ContactsPages; page++)
                {
                    var r = Link.Contacts(refresh && page == 0, off, ContactsPage);
                    if (!r.Ok) { err = r.NoAnswer ? "Hallow Remote didn't answer - type a number." : r.Unknown ? "Your phone's contacts show here with Hallow Remote 1.36 or newer on this PC - until then, type a number." : Fmt.OneLine(r.Text, 200); break; }
                    var d = J.Obj(r.Json); var l = J.Arr(J.Get(d, "contacts")).Select(Parse.Contact).Where(x => x != null).ToList();
                    all.AddRange(l); pending = J.Bool(d, "pending") ?? false; complete = J.Bool(d, "complete") ?? false; at = J.Time(d, "at");
                    var got = J.Arr(J.Get(d, "contacts")).Count();
                    if (!(J.Bool(d, "more") ?? false) || got == 0) break;
                    off += got;
                }
                OnUi(() =>
                {
                    if (n != contactsSeq) return;
                    ContactsLoading = false; ContactsPending = err == null && pending;
                    if (err != null) ContactsWhy = err;
                    else { if (complete || all.Count > 0) { Contacts = all; ContactsAt = at; } ContactsWhy = null; }
                    Fire();
                });
            }, "contacts");
        }
        // msg-watch: the phone finished sending them (or couldn't)
        void OnContactsEvent(Dictionary<string, object> e)
        {
            if (J.Bool(e, "ok") == false) { ContactsPending = false; ContactsWhy = "Your phone couldn't send your contacts: " + Fmt.OneLine(J.Str(e, "error") ?? "no reason given", 160) + " - type a number."; return; }
            if (NewMode || ContactsPending || Contacts != null) LoadContacts(false);
        }
        // the list as shown: favourites first with nothing typed; else names and numbers that match
        public List<PhoneContact> ContactMatches(string typed)
        {
            if (Contacts == null) return new List<PhoneContact>();
            var q = (typed ?? "").Trim(); var digits = new string(q.Where(char.IsDigit).ToArray());
            IEnumerable<PhoneContact> l = Contacts;
            if (q.Length > 0) l = l.Where(c => (c.Name ?? "").IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || digits.Length >= 2 && digits.Length == q.Count(ch => !" +-().".Contains(ch)) && c.Numbers.Any(x => new string(x.Number.Where(char.IsDigit).ToArray()).Contains(digits)));
            return l.OrderByDescending(c => q.Length == 0 ? c.Starred : (c.Name ?? "").StartsWith(q, StringComparison.CurrentCultureIgnoreCase))
                .ThenBy(c => c.Name ?? "~", StringComparer.CurrentCultureIgnoreCase).Take(q.Length == 0 ? 80 : 40).ToList();
        }
        public void PickContact(PhoneContact c, ContactNumber n)
        {
            if (c == null) return;
            if (n == null) { if (c.Numbers.Count == 1) n = c.Numbers[0]; else { Choosing = c; Fire(); return; } }
            AddPerson(c.Name, n.Number);
        }
        public void StopChoosing() { Choosing = null; Fire(); }
        public string AddPerson(string name, string number)
        {
            Choosing = null;
            if (!Sms.ValidNumber(number)) return "That isn't a number to text.";
            if (NewPeople.Count >= MaxPeople) { Fire(); return "A group text goes to " + MaxPeople + " people at most."; }
            if (!NewPeople.Any(p => Sms.SameNumber(p.Number, number) || p.Number == Sms.CleanNumber(number))) NewPeople.Add(new Recipient { Name = name, Number = Sms.CleanNumber(number) });
            NewTo = ""; Fire(); return null;
        }
        // Enter in the To box: a typed number becomes a person; one matching contact is picked
        public bool AddTyped()
        {
            var t = (NewTo ?? "").Trim(); if (t.Length == 0) return false;
            if (Sms.ValidNumber(t)) { var known = Contacts == null ? null : Contacts.FirstOrDefault(c => c.Numbers.Any(x => Sms.SameNumber(x.Number, t))); return AddPerson(known != null ? known.Name : null, t) == null; }
            var m = ContactMatches(t); if (m.Count == 1) { PickContact(m[0], null); return true; }
            return false;
        }
        public void RemovePerson(Recipient p) { if (p != null && NewPeople.Remove(p)) Fire(); }
        // who New message sends to: the people picked (+ a number still typed), or (as before 1.5) the typed name / number
        public string NewTarget(out string to, out Conversation existing)
        {
            to = null; existing = null;
            var typed = (NewTo ?? "").Trim();
            if (NewPeople.Count == 0) { to = ResolveTo(typed, out existing); return to == null ? "Type a phone number, or pick a contact from your conversations." : null; }
            var nums = NewPeople.Select(p => p.Number).ToList();
            if (typed.Length > 0)
            {
                if (!Sms.ValidNumber(typed)) return "Pick someone from the list for \"" + Fmt.OneLine(typed, 30) + "\", or clear it.";
                if (!nums.Any(x => Sms.SameNumber(x, typed))) nums.Add(Sms.CleanNumber(typed));
            }
            if (nums.Count == 1) { var one = nums[0]; existing = Threads.FirstOrDefault(c => !c.Group && c.Addresses.Any(a => Sms.SameNumber(a, one))); to = one; return null; }
            if (nums.Count > MaxPeople) return "A group text goes to " + MaxPeople + " people at most.";
            if (!Status.GroupSend) return "Texting several people at once goes as one group text - that needs Hallow Remote 1.31.1 on this PC and Remote for Android 1.8.1 on the phone. Pick one person for now.";
            existing = Threads.FirstOrDefault(c => c.Group && c.Addresses.Count == nums.Count && nums.All(x => c.Addresses.Any(a => Sms.SameNumber(a, x))));
            to = string.Join(",", nums);
            return null;
        }
    }

    public partial class MainWindow
    {
        void ToKey(KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; if (!C.AddTyped()) compose.Focus(); }
            else if (e.Key == Key.Back && toBox.Text.Length == 0 && C.NewPeople.Count > 0) { e.Handled = true; C.RemovePerson(C.NewPeople.Last()); }
        }
        UIElement PersonChip(Recipient p)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var t = T(p.Shown, 12, "Text", FontWeights.SemiBold); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 2, 0); t.ToolTip = p.Number; sp.Children.Add(t);
            var x = Ui.IconBtn("x", "Remove " + p.Shown, () => C.RemovePerson(p)); x.Padding = new Thickness(6, 4, 6, 4); AName(x, "Remove " + p.Shown); sp.Children.Add(x);
            return new Border { Child = sp, Background = Ui.Res("SelBg"), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 6, 6) };
        }
        UIElement ContactRow(PhoneContact c, ContactNumber only)
        {
            var g = new DockPanel();
            var av = Avatar(c.Name ?? c.Numbers[0].Number, c.Photo, 32, c.Id == null ? null : "c:" + c.Id); av.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(av, Dock.Left); g.Children.Add(av);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(T(only != null ? only.Kind : (c.Name ?? Fmt.Number(c.Numbers[0].Number)) + (c.Starred ? "  ★" : ""), 12.5, "Text", FontWeights.SemiBold));
            sp.Children.Add(Muted(only != null ? only.Number : c.Numbers.Count == 1 ? c.Numbers[0].Kind + " · " + c.Numbers[0].Number : c.Numbers.Count + " numbers · " + string.Join(", ", c.Numbers.Take(2).Select(n => n.Kind))));
            g.Children.Add(sp);
            var row = RowShell(g, false, () => C.PickContact(c, only), null);
            AName(row, only != null ? c.Name + ", " + only.Kind + " " + only.Number : c.Name);
            return row;
        }
        UIElement NewMessage()
        {
            var dp = new DockPanel();
            var sub = C.NewPeople.Count > 1 ? "One group text to " + C.NewPeople.Count + " people, from your phone" : "To a contact, a number, or several people for a group text";
            UIElement refresh = null;
            if (C.ContactsBlocked() == null) { var rb = Ui.IconBtn("Refresh contacts", "Get your contacts from the phone again", () => C.LoadContacts(true)); rb.IsEnabled = !C.ContactsLoading; AName(rb, "Refresh contacts"); refresh = rb; }
            var head = ThreadHeader("New message", sub, null, refresh); DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            var to = new DockPanel { Margin = new Thickness(Narrow ? 12 : 20, 0, Narrow ? 12 : 20, 8) };
            var lab = T("To", 12.5, "Muted", FontWeights.SemiBold); lab.Margin = new Thickness(0, 7, 12, 0); lab.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(lab, Dock.Left); to.Children.Add(lab);
            var right = new StackPanel();
            if (C.NewPeople.Count > 0) { var wp = new WrapPanel(); foreach (var p in C.NewPeople) wp.Children.Add(PersonChip(p)); right.Children.Add(wp); }
            toBox.Style = Ui.St("Field"); AName(toBox, "To"); if (toBox.Text != C.NewTo) toBox.Text = C.NewTo;
            var tg = new Grid(); tg.Children.Add(toBox);
            Hint(tg, toBox, C.NewPeople.Count > 0 ? "Add someone else" : C.Contacts != null ? "Search your contacts, or type a number" : "Name or phone number", 11);
            right.Children.Add(tg);
            to.Children.Add(right);
            DockPanel.SetDock(to, Dock.Top); dp.Children.Add(to);
            var comp = ComposeArea("new:"); DockPanel.SetDock(comp, Dock.Bottom); dp.Children.Add(comp);
            var list = new StackPanel { Margin = new Thickness(Narrow ? 8 : 16, 4, Narrow ? 8 : 16, 0) };
            var typed = C.NewTo.Trim();
            if (C.Choosing != null)
            {
                var ch = C.Choosing;
                var back = Ui.Ghost("Back to the list", null, C.StopChoosing); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(6, 0, 0, 6); list.Children.Add(back);
                list.Children.Add(Pad(T("Which number for " + (ch.Name ?? "this contact") + "?", 12.5, "Text", FontWeights.SemiBold)));
                foreach (var n in ch.Numbers) list.Children.Add(ContactRow(ch, n));
            }
            else
            {
                if (C.ContactsWhy != null) list.Children.Add(Banner("circle-info", Amber, C.ContactsWhy, null));
                else if (C.Contacts == null && C.ContactsPending) list.Children.Add(Pad(WrapMuted("Your phone is sending your contacts - they show here in a moment.")));
                else if (C.Contacts == null && C.ContactsLoading) list.Children.Add(Pad(WrapMuted("Getting your contacts from the phone...")));
                if (typed.Length > 0 && Sms.ValidNumber(typed) && !C.NewPeople.Any(p => Sms.SameNumber(p.Number, typed)))
                {
                    var g = new DockPanel(); var ic = Ic("plus", 14, Accent.Brush); ic.Margin = new Thickness(9, 0, 19, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
                    var sp = new StackPanel(); sp.Children.Add(T(typed, 12.5, "Text", FontWeights.SemiBold)); sp.Children.Add(Muted(C.NewPeople.Count > 0 ? "Add this number (Enter)" : "Text this number - or press Enter to add someone else too")); g.Children.Add(sp);
                    list.Children.Add(RowShell(g, false, () => C.AddTyped(), null));
                }
                if (C.Contacts != null)
                {
                    var m = C.ContactMatches(typed);
                    if (typed.Length > 0 && m.Count == 0 && !Sms.ValidNumber(typed)) list.Children.Add(Pad(WrapMuted("No contact matches \"" + Fmt.OneLine(typed, 30) + "\" - type a phone number instead.")));
                    foreach (var c in m) list.Children.Add(ContactRow(c, null));
                    if (typed.Length == 0 && C.Contacts.Count == 0) list.Children.Add(Pad(WrapMuted("Your phone has no contacts with a number - type one.")));
                }
                else
                {
                    // without the phone's contacts: as before 1.5 - people you've texted, by name or number
                    var sug = C.NewPeople.Count == 0 ? C.Suggestions(C.NewTo) : new List<Conversation>();
                    Conversation ex; var resolved = C.NewPeople.Count == 0 ? C.ResolveTo(C.NewTo, out ex) : null;
                    if (typed.Length > 0 && resolved == null && sug.Count == 0 && !Sms.ValidNumber(typed)) list.Children.Add(Pad(WrapMuted("Type a phone number (e.g. +1 555-0100), or the name of someone you've texted before.")));
                    foreach (var c in sug)
                    {
                        var g = new DockPanel();
                        if (c.Addresses.Count == 1) { var cb = CallButton(c, c.Title); cb.VerticalAlignment = VerticalAlignment.Center; cb.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(cb, Dock.Right); g.Children.Add(cb); }   // 1.2: call a contact
                        var av = Avatar(c.Title, c.Photo, 32, Photos.ConvOwner(c)); av.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(av, Dock.Left); g.Children.Add(av);
                        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(T(c.Title, 12.5, "Text", FontWeights.SemiBold)); sp.Children.Add(Muted(string.Join(", ", c.Addresses))); g.Children.Add(sp);
                        var cc = c; list.Children.Add(RowShell(g, false, () => C.OpenThread(cc), null));
                    }
                }
                if (typed.Length == 0 && C.NewPeople.Count == 0) list.Children.Add(Pad(WrapMuted("Texts and pictures go out from your phone, with your number. Pick several people for one group text.")));
                if (C.Contacts != null && C.ContactsAt.HasValue && typed.Length == 0)
                    list.Children.Add(Pad(WrapMuted(C.Contacts.Count + (C.Contacts.Count == 1 ? " contact" : " contacts") + " from your phone, as of " + Fmt.ListTime(C.ContactsAt.Value, C.Now()) + (C.ContactsPending ? " - getting them again..." : "") + ". Kept in memory only, never saved on this PC.")));
            }
            dp.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false });
            if (!C.Inline) Dispatcher.BeginInvoke(new Action(() => { if (toBox.Text.Length == 0 && toBox.IsVisible && C.NewPeople.Count == 0) toBox.Focus(); }), DispatcherPriority.Input);
            return dp;
        }
    }
}
