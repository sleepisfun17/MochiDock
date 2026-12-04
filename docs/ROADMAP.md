# MochiDock roadmap and handoff

Status as of 2026-12-04. Read this with [AGENTS.md](../AGENTS.md), which has the rules, the architecture and the commands, and [docs/README.md](README.md) for the layout and feature status. Update this file when an item is finished, started or dropped.

## Where things stand

- **Released:** v0.5.19-beta, tag `v0.5.19-beta`.
- **On `main` but not released yet:** the `[Unreleased]` section of [CHANGELOG.md](../CHANGELOG.md). That covers the Settings reorganisation into 19 sections, the regrouped tray menu and quick settings card, settings saved only from `MainViewModel`, the WhatsApp view-model extraction (drafts stay with their chat), the Discord dock items clearing with their toast, and links opening with normal rights.
- **Checks:** every check passes on `main`: the build with warnings as errors, `MochiDock.Tests`, `MochiDock.AppTests`, all 21 render harnesses, `git diff --check` and `scripts/check-docs.ps1`.

## Waiting for a person (runtime checks)

Agents never launch `MochiDock.exe` (see AGENTS.md section 3), so these need the user on a real PC. Record the results in the human runtime checklist in [docs/README.md](README.md).

1. **Settings window:**
   - Click through all 19 sections in Default and Matcha.
   - Record each shortcut in Settings > Shortcuts by pressing keys, and check that each one fires.
   - Search for "discord", "charger" and "do not disturb", and check that the matching row is scrolled to and blinks.
2. **Tray icon menu:**
   - Check the groups: Open, Dock, Notifications, Privacy, Display (Monitor and Resolution), Settings.
   - Check that the Start with Windows check follows the logon task.
   - Check that Settings… keeps an open window on its section.
   - Check that the Privacy screen and Toggle resolution labels hide their key while that shortcut is off.
3. **Quick settings card:**
   - Check the five groups.
   - Check that Pin dock open, Pin stats to capsule and the Privacy screen button work.
   - Check that the mascot dropdown changes the mascot.
   - Check that every "›" link opens its section.
4. **WhatsApp:** type a reply without sending it, then mute that chat. The card must move to the next chat with an empty reply box. Normal replies, reactions and read sync must still work.
5. **Discord:** opening a message in Discord must remove its dock item within about a second.
   - This needs Windows notification access. On the user's PC, Health currently reports it as denied.
   - If items vanish as soon as they arrive, Discord's toasts are not kept in Action Center.
6. **Links and folders open with normal rights:** the Quran link, a meeting Join link, Show in folder on a download, and Mailspring from an email.
7. **Release lifecycle (audit item MD-16):** a clean install, an update from an older version (v0.5.19-beta to the next release covers it), and uninstalling with data kept and with data deleted. Use a spare PC or a virtual machine for the clean install.

## Next work, in order

1. **Release v0.5.20-beta**, once items 1-6 above are checked. Follow "Releasing a version" in [docs/README.md](README.md): bump `<Version>` and `MyAppVersion`, turn `[Unreleased]` into the version section, tag and push. The Release workflow makes a draft; the user publishes it.
2. **Join from the meeting reminder** (small): a Join button on the reminder capsule notice, reusing the Today card's join link and `AgendaLogic.IsJoinUrlAllowed`.
3. **Email and Discord view models** (medium, code health): move both out of `MainViewModel.Notifications.cs` the way WhatsApp was moved (`WhatsAppViewModel` with an `IWhatsAppHost` and an app test with a fake host). The notification queue, rotation and announcement routing stay in `MainViewModel`.
4. **Dock follows the active monitor** (medium): an option to move the dock to the monitor with the foreground window.
5. **Week-in-review card** (medium): playtime, focus time, meetings and mail for the week.
6. **Smaller `MainViewModel.cs`** (medium to large): the gaming and locked-screen summaries are the biggest parts left.
7. **Translations** (large): Japanese and Indonesian.

## Known limits (not bugs)

- **Replying to Discord from the dock is not possible.** Windows offers no way to use another app's notification buttons, and Discord's private API is off-limits. The dock opens Discord but cannot open the exact chat, because the notification listener exposes no launch arguments.
- **Notification access is one Windows permission for every app.** While Windows denies it, Discord and other apps stay silent. MochiDock asks only at startup, so after allowing it, restart MochiDock.
- **CPU temperature without PawnIO is an estimate** and is never used for alerts.
- **Outlook support is Classic Outlook only**, read through the non-elevated helper.

## The 2026 codebase audit

`docs/CODEBASE_AUDIT.md` is an older local snapshot. It is not committed and may not exist on other machines. Its findings MD-01 to MD-15, MD-17 and MD-18 have since been fixed in the source. MD-14 (keyboard and Narrator) still needs a person's pass, and MD-16 is item 7 above. Do not act on the audit without checking the current source first.
