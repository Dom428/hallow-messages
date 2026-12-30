# Hallow Messages

Your Android phone's texts and notifications on your Windows PC - the Phone Link idea, but through **Hallow Remote**, on your own
network, with nothing going to any server. Conversations with names and photos, the thread with pictures, sending with a character
counter and a clear "sent / failed - retry", your phone's notifications with inline reply, a notice with **Decline** when a
call comes in - and **Answer**, to talk through this PC's speakers and microphone - and **Call** - your phone places a call for
you, the way Phone Link does. Pictures go from the PC too, and New message lists your phone's contacts.

It's part of the Hallow family: a window with a tray icon, light and dark looks with the Hallow accent, the family pipe,
`status.json` (counts only), crash reports that stay on this PC, and its own updates from GitHub that ask first.

**Needs:** Hallow Remote 1.31 or newer on this PC, paired with Remote for Android 1.8 or newer, with *Messages on your PC*
switched on in the phone app. Replying to a **group** text needs Hallow Remote 1.31.1 and Remote for Android 1.8.1. **Calling**
from the PC needs Hallow Remote 1.32 and Remote for Android 1.9, with *Let my PC start calls* switched on in the phone app.
**Full history**, **scheduled texts** and **phone backups** need Hallow Remote 1.33 and Remote for Android 1.10. **Answering calls on
this PC** needs Hallow Remote 1.35 and Remote for Android 1.12 (with *Answer calls on my PC* switched on), and the phone paired
with this PC over Bluetooth. **Sending a picture** and **your contacts in New message** need Hallow Remote 1.36 and Remote for Android 1.14.
**iPhone / Android tags** and **Spam & blocked staying off this PC** need Hallow Remote 1.38 and Remote for Android 1.17 (with Hallow Messages for Android 1.12).

## What's new in 1.9

- **A new look**: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (hover for the name)
  with Settings at the bottom, and the open conversation on its own round card. The bubble colours look the same as before.

## What's new in 1.8

- **Switches, tabs and option buttons work for screen readers and other accessibility tools** (before, they only looked switched: nothing was saved).

## What's new in 1.7

- **Contact photos kept in memory** - a contact's photo is now decoded once and shared by the conversation list, the open
  conversation, New message, the pop-ups and the Calling card, instead of again on every redraw. When texts go back and forth fast,
  the window no longer re-reads every photo (and every picture in the conversation) each time one arrives, so it stays smooth.
- **No flicker, nothing moves** - a photo shows at once from memory; initials only when there's no photo, in the same size circle.
  When your phone sends a different photo for someone it shows straight away, and the old one is let go.
- **Memory only** - at most 200 photos or 30 MB (and 60 conversation pictures or 48 MB); nothing is written to disk. Forget
  everything clears it, and so does a conversation leaving this PC (Spam & blocked).
- Works with the Hallow Remote and phone app you have - nothing to update.

## What's new in 1.6.1

- **Fixed: a crash on quit.** Closing the window called Quit while WPF was still closing it, and Quit closed the window again ("Cannot ... Close ... while a Window is closing"). Quit now runs right after the close; a test closes the window the way the X does.

## What's new in 1.6

- **Who is on iPhone or Android** - a conversation's header shows a small *iPhone* or *Android* tag when your phone's Hallow Messages
  knows for sure (you set it there, or there was strong evidence). When it doesn't know, nothing is shown - it's never guessed.
- **Their bubbles in their own colour** - the other person's bubbles get a soft tint, so they never look like yours: blue for
  iPhone, lilac for Android, slate when it isn't known (another tint when your accent is close to it). Easy to read in light and
  dark. Settings > Window and look > *Their bubbles: grey (the old look)* brings the old grey back.
- **Spam & blocked stays off this PC** - a conversation your phone puts in Spam & blocked (or deletes) leaves this PC too: the
  list, search, the full history kept here, its pin and draft. No pop-up for it.
- Needs Hallow Remote 1.38 and Remote for Android 1.17 with Hallow Messages for Android 1.12 on the phone. With older ones nothing
  changes - no tags, nothing dropped - and the bubbles still get their tint.

## What's new in 1.5

- **Send a picture from your PC** - in any conversation, one person or a group: the **picture button** next to the box (Windows'
  Open dialog), **drag** a picture file onto the box, or **paste** one with **Ctrl+V** or the box's right-click **Paste** (the
  clipboard is only looked at when you press one of those). A chip above the box shows it small with its size and **Remove**;
  words are optional. Before it goes, this PC makes it small: turned upright, see-through parts on white, a JPEG with its longest
  side 1600 pixels at most, and smaller steps until it's under about 300 KB. Your phone sends it as one picture message (MMS, it
  needs mobile data there); the bubble shows the picture at once, then *Sending...*, *Sent*, or *Not sent - <why>* with **Retry**
  (a picture waits up to 5 minutes for the phone).
- **Your contacts in New message** - New message lists your phone's contacts (favourites first) with their photos: type to search
  by name or number, pick one (a contact with several numbers asks which - Mobile, Home, Work...), or pick **several people for one
  group text** (Backspace removes the last). Typing a number still works; Enter adds it. **Refresh** asks the phone again. The list
  is kept in memory only - in Hallow Remote and here - and never saved on this PC.
- Needs Hallow Remote 1.36 and Remote for Android 1.14 (and the phone's *Contacts* permission for the list). With older ones the
  picture button says what to update, New message says why there's no list, and everything else works as before.

## What's new in 1.4

- **Answer calls on your PC** - an incoming call's bar and corner notice get **Answer** (next to Decline). Pressing it connects
  this PC to your phone's Bluetooth hands-free link (as a headset would be), asks your phone to answer (Hallow Remote 1.35 passes
  it on; Remote for Android 1.12 answers), and you talk through this PC. While the call goes on: who, a **timer**, the speaker
  and microphone in use, **Mute** (this PC's microphone), **Move audio to phone** / **to PC**, and **End call**. When it ends,
  everything this PC changed (the communications device, the mute, a Bluetooth link it connected) goes back.
- **Only when you press Answer** - nothing is ever answered or routed by itself, and the call keeps ringing on the phone too (an
  emergency callback can always be answered there). If the phone doesn't answer within 30 seconds, it says so and puts things back.
- **Settings > Calls on this PC** checks each step - Hallow Remote 1.35, Remote for Android 1.12, its *Answer calls on my PC*
  switch and permission, the phone paired with this PC over Bluetooth, its hands-free audio here - and fixes what it can:
  **Open Bluetooth settings**, **Open Sound settings**, **Connect now**, and which device is your phone when several are paired.
- No Bluetooth link to the phone? Answer still works with the sound on the phone, and says how to set it up: *Bluetooth settings
  > pair your phone (allow Phone calls for this PC on the phone) > Sound settings > "<phone> Hands-Free"*.
- With an older Hallow Remote or phone app, there's no Answer (Settings says which to update); everything else works as before.

## What's new in 1.3

- **Full history on this PC** (Settings > *Full history on this PC*, off until you turn it on) - every text from your phone, kept
  **encrypted** on this PC: AES-256-GCM, with a key sealed for your Windows account (DPAPI), so the copy can't be read from another
  account or PC. It's fetched quietly in the background, a page of 200 at a time (2 s apart at least, slower after an error),
  newest first, and goes on where it stopped after a restart. **How far back**: 3 months, 1 year (the default) or everything.
  **Pause** / **Resume**, how many texts are kept and how much room they take, and **Forget history on this PC** (asks first).
- **Search finds anything** once history is on - at once, on this PC: words, `"a phrase"`, `from:Alex`, `from:me`,
  `has:picture`, `before:2026-01-31`, `after:2025-06-01`, `on:yesterday`. A result opens its conversation **at that text**
  (marked), with *Show the newest* to go back; *Load older messages* goes back as far as the history does.
- **Scheduled texts** - the clock button under **Send** (*Schedule*): write the text, pick the day and time (or *In 1 hour*,
  *Tonight 8 PM*, *Tomorrow 9 AM*), and your **phone** sends it then - with this PC off too. A **Scheduled** page lists them:
  **Edit** the words or the time, **Cancel it** (asks first). If the phone was off and a text is more than a day late, the phone
  holds it: **Send now** asks first. When the phone only allows inexact alarms it says so (it may go a few minutes late).
- **Phone backups** - Settings > *Phone backups* shows the backups Hallow Messages for Android sends to this PC through Remote for
  Android 1.10 and Hallow Remote 1.33 (which keeps the newest few in a folder you pick there), and opens that folder.
- With an older Hallow Remote or phone app nothing changes: everything works as before, and each new part says what to update.

## What's new in 1.2

- **Call from your PC** - a **Call** button in a conversation's header (one person - a group can't be called), *Call* in a
  conversation's right-click menu, a Call button on the contacts under New message, and a small **dial pad** (the button next to
  New message, or Ctrl+D): a number box, the keys, Delete, **Paste** (takes the number out of what you copied), and the SIM when
  your phone has two. Your phone places the call in its own phone app - you talk on the phone or its headset.
- **"Calling ... on your phone"** while it goes - in the dial pad's window and as a bar at the top of the window, with **End call**
  (it ends the call that's going on; a ringing call is still Decline). When the phone hangs up, the bar goes.
- **Plain reasons when it can't** - Hallow Remote too old (update to 1.32), the phone app too old (update Remote for Android to
  1.9), not allowed on the phone (where to switch *Let my PC start calls* on, or the Phone permission), the phone not connected,
  or the phone refused (already in a call, ...). Settings > *Calls from your PC* says whether calling works right now.
- **Never an emergency number** - 911, 112, 999 and the rest are never dialled from the PC: "Call emergency numbers from the phone
  itself". Service codes like `*#06#` aren't either. Hallow Remote and the phone check again with the same rules (and the phone
  with Android's own list for where it is).
- With an older Hallow Remote or phone app nothing changes: messages work as before, and Call says what to update.

## What's new in 1.1

- **Pop-ups for new texts, with quick reply** - a small card in the bottom-right corner of the screen, in the app's own look: who
  it's from, the text, the picture (small), a **Reply** box with **Send**, **Mark as read** and **Open**. One per conversation (a
  second text from the same people updates it - "2 new messages"), the newest on top, three at most; each goes away by itself after
  a few seconds unless you point at it or type in it. They come while Hallow Messages runs - with the window closed too, as long as
  it's in the tray.
- **Quiet when it should be** - no pop-ups while a full-screen game runs or while Windows' **Do Not Disturb / Focus Assist** is on;
  those texts are counted and you get one line afterwards. Settings > *Pop-ups on this PC*: turn pop-ups off, or **Hide message
  text in pop-ups** (only who it's from - no words, no picture).
- **Group texts shown properly** - a group is called by its people ("Casey, Robin and +1 555-0158"), or by its name if it has one;
  the line under the title lists everyone; each text in it says who wrote it (in their own colour). A reply goes to **everyone, as
  one group text** from your phone (needs Hallow Remote 1.31.1 + Remote for Android 1.8.1; with older ones the reply box says so
  and nothing is sent).

## What's new in 1.0

- First release: the conversation list (names, photos, last text, time, unread, pinned, search across every text), the
  conversation (bubbles, days, sent / delivered / failed with Retry, MMS pictures inline, links opened only when clicked, copy),
  sending (Enter sends, Shift+Enter for a new line, character / text counter), New message to a number or a contact, phone
  notifications (live, inline reply, Dismiss, Clear all), the incoming-call notice with Decline, quiet notices during games, and
  plain-words help for every state (Remote not installed / not running / too old, phone not paired, Messages off, permissions).

## What it does

- **Messages** - on the left every conversation, newest first: the contact's name and photo (or the number), the last text, when,
  how many are unread; **pinned** ones on top (right-click > Pin). **Search** filters the list by name or number at once and, from
  two letters, searches every text Hallow Remote has (the matching word in bold). On the right the conversation: your texts on the
  right in the accent colour, theirs on the left, a line for each day, the time under each run of texts, and for yours *Sending...*,
  *Sent*, *Delivered* or *Not sent - <why>* with **Retry**. Group texts show who wrote each one. **MMS pictures** show inline
  (Hallow Remote fetches each one from the phone, up to 2 MB) - click one to open it in Windows' viewer. **Links** are underlined and
  open in your browser only when you click them - nothing is fetched or previewed before. Right-click a text: **Copy text**, **Open
  image**, **Retry**. Older texts: **Load older messages** at the top.
- **Sending** - the box at the bottom: **Enter** sends, **Shift+Enter** starts a new line. The counter shows characters out of 160
  (70 when the text has an emoji or another character outside the SMS alphabet), and once it's longer, how many texts it takes and
  what's left in the last one. Texts go out from your phone, as SMS, with your number. **Pictures** (1.5): the picture button, drag
  and drop or Ctrl+V - sent as MMS, made small here first. **New message** (Ctrl+N) sends to a number, to one of your phone's
  contacts (1.5; search by name or number, several people = one group text), or to someone you've texted before. A text the phone doesn't confirm within two
  minutes turns into *Not sent* with Retry. Each conversation keeps its own half-typed draft.
- **Notifications** - your phone's notifications as they arrive: the app, the title, the text, when. **Reply** right there when the
  app allows it (a chat app's reply box), **Dismiss** (gone on the phone too), **Clear all** (asks first).
- **Calls** - when the phone rings, a notice in the corner of the screen (and a bar in the window) with the caller's name and
  **Decline**. Answer on the phone.
- **Notices on the PC** - a small notice in the corner for each new text (click = that conversation); off, or without the text,
  in Settings. **Never while a game runs**: they're counted, and after the game one line says how many texts came. Opening a
  conversation marks it read on this PC (Android doesn't let other apps change its own read marks).
- **When something's missing** the window says so in plain words, with what to do: Hallow Remote not installed, not running (with
  **Open Hallow Remote**), older than 1.31, no phone paired, Messages off on the phone, the SMS permission missing - and as a slim
  line when only some permissions are missing (contacts: no names; notification access: no notifications), when the phone is away,
  or when Hallow Remote stops while the window is open.
- **Settings** - notices on / off and with or without the text, **Start with Windows in the tray** (off by default), close to the
  tray, look and accent, and **Forget everything on this PC** (asks first): Hallow Remote clears its encrypted copy of your texts
  (`msg-forget`) and Hallow Messages its pins and read marks. Nothing on the phone is touched.
- **Keys** - Ctrl+N new message, Ctrl+F search, F5 ask Hallow Remote again, Esc back to the list (narrow window).

## Privacy

- Your texts go phone -> Hallow Remote on this PC (the existing pairing, over your home network or Tailscale) -> this window,
  through Hallow Remote's pipe, which only your Windows account can open. No server, no account, no cloud.
- Unless you turn on *Full history*, Hallow Messages never writes a text, a name or a number to disk: `local.json` holds pinned
  conversation ids and "read up to" times only. Hallow Remote keeps its own encrypted (DPAPI) copy, capped, which *Forget
  everything* clears.
- *Full history* (1.3, off by default) keeps your texts in `history\log.bin`, each record AES-256-GCM encrypted with a key
  that is sealed for your Windows account (DPAPI) - unreadable from another account or PC. *Forget history* (and *Forget
  everything*) deletes the file and the key.
- Other Hallow apps (and `status.json`) only see counts: conversations, unread, notifications, sending, failed, a call ringing,
  scheduled texts, how many texts the history holds.
- A picture you send (1.5) is made small in memory and handed to Hallow Remote - never written to disk here. Your phone's
  contacts (1.5) are held in memory only, by Hallow Remote and by this window, and cleared by *Forget everything*.
- **RCS chats can't be shown** - Android doesn't give other apps access to them. SMS and MMS only.

## How it talks to Hallow Remote

One line per connection on Hallow Remote's family pipe (`HallowFamily.Remote.<user>`), answers `ok <json>` / `error <text>`:
`msg-status`, `msg-threads [offset count]`, `msg-thread <id> [before]`, `msg-search <text>`, `msg-send <to> <base64 body>`,
`msg-reply <key> <idx> <base64 text>`, `msg-dismiss <key>`, `msg-decline-call`, `msg-mms <messageId> <partId>` (a temp file path),
`msg-watch [cursor]` (a long poll for texts, notifications, calls and send results) and `msg-forget`. A Remote that answers
`error unknown command` is older than 1.31. 1.2 adds `msg-dial <number> <sim|-> <requestId>` and `msg-end-call` (Hallow Remote
1.32; `msg-status` says `dial` / `dialOn` / `endCall` / `sims`, and `msg-watch` brings `dial` / `end-call` events with the phone's
answer) - the number is cleaned and checked here first (`src/Calls12.cs`, the same rules as Remote and the phone). 1.3 adds `msg-history <cursor|-> <limit> <sinceMs> <waitS>`,
`msg-schedule <to> <atMs> <base64 body> <clientId|-> [scheduleId]`, `msg-schedule-cancel <id>`, `msg-schedules [refresh]` and
`msg-backups` (Hallow Remote 1.33; `msg-status` says `historyV` / `history` / `scheduleV` / `schedule` / `scheduleCount` / `backupV`,
and `msg-watch` brings `schedule` / `schedule-cancel` / `schedules` / `backup` events). 1.5 adds `msg-send-picture <to[,to]> <base64 JPEG> <base64 text|-> [clientId]`
(the answer comes as a `sent` event, like a text's) and `msg-contacts [refresh|-] [offset] [count]` (pages of contacts; a `contacts`
event when the phone has sent them) - Hallow Remote 1.36; `msg-status` says `pictureV` / `picture` / `pictureMax` / `contactsV` /
`contactsList` / `contactsOn`. The JSON is read leniently (see `src/Model.cs`), so names Remote adds later don't break
anything.

## The family pipe and `--cmd`

`HallowFamily.Messages.<user>` (this Windows user only), or `HallowMessages.exe --cmd <line>`:
`ping`, `status`, `open [messages|notifications|settings]`, `menu` / `invoke <id>` (Hallow Hub's menu, incl. `new`), `quit`
(refused with `error busy` while a text is being sent). `%APPDATA%\HallowMessages\status.json` has the same counts.

## Build

`.\build.ps1` (the C# compiler that ships with Windows, .NET Framework 4.8, nothing to install); `.\build.ps1 -Tests` also builds
`tests\MessagesTests.exe`, which runs everything against a fake Hallow Remote on a test-only pipe in its own process, with made-up
conversations - never the real Remote, phone, clipboard or registry. `HallowMessages.exe --snap <folder>` draws every screen in dark
and light, wide and narrow, from a made-up phone.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
