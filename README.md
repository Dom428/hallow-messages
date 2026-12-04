# Hallow Messages

Your Android phone's texts and notifications on your Windows PC - the Phone Link idea, but through **Hallow Remote**, on your own
network, with nothing going to any server. Conversations with names and photos, the thread with pictures, sending with a character
counter and a clear "sent / failed - retry", your phone's notifications with inline reply, and a notice with **Decline** when a
call comes in.

It's part of the Hallow family: a window with a tray icon, light and dark looks with the Hallow accent, the family pipe,
`status.json` (counts only), crash reports that stay on this PC, and its own updates from GitHub that ask first.

**Needs:** Hallow Remote 1.31 or newer on this PC, paired with Remote for Android 1.8 or newer, with *Messages on your PC*
switched on in the phone app. Replying to a **group** text needs Hallow Remote 1.31.1 and Remote for Android 1.8.1.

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
  what's left in the last one. Texts go out from your phone, as SMS, with your number. **New message** (Ctrl+N) sends to a number or
  to someone you've texted before (type their name - suggestions show as you type). A text the phone doesn't confirm within two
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
- Hallow Messages never writes a text, a name or a number to disk: `local.json` holds pinned conversation ids and "read up to"
  times only. Hallow Remote keeps its own encrypted (DPAPI) copy, capped, which *Forget everything* clears.
- Other Hallow apps (and `status.json`) only see counts: conversations, unread, notifications, sending, failed, a call ringing.
- **RCS chats can't be shown** - Android doesn't give other apps access to them. SMS and MMS only.

## How it talks to Hallow Remote

One line per connection on Hallow Remote's family pipe (`HallowFamily.Remote.<user>`), answers `ok <json>` / `error <text>`:
`msg-status`, `msg-threads [offset count]`, `msg-thread <id> [before]`, `msg-search <text>`, `msg-send <to> <base64 body>`,
`msg-reply <key> <idx> <base64 text>`, `msg-dismiss <key>`, `msg-decline-call`, `msg-mms <messageId> <partId>` (a temp file path),
`msg-watch [cursor]` (a long poll for texts, notifications, calls and send results) and `msg-forget`. A Remote that answers
`error unknown command` is older than 1.31. The JSON is read leniently (see `src/Model.cs`), so names Remote adds later don't break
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
