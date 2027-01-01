# Side Taskbar · Upgrade and migrate settings

**English** · [简体中文](README.zh-CN.md) · [日本語](README.ja-JP.md) · [한국어](README.ko-KR.md) · [Download for Windows x64](https://github.com/Zhy54/Side.Taskbar/releases)

## Choose your upgrade path

| Starting point | What to do |
| --- | --- |
| [Window Shelf 1.1.4](https://github.com/Zhy54/window-shelf/releases/tag/v1.1.4) | The two apps use separate folders. Import settings first, then recover groups and tasks from the old folder or a backup. |
| Side Taskbar 2.0.0.0 Beta to stable | The same Windows account keeps using `%LOCALAPPDATA%\Side.Taskbar`. Back up the folder and switch packages. Early Beta exports may lack groups and tasks. |
| Later Side Taskbar upgrades | Check the target release notes. No import is needed when the data folder stays the same. On another PC or account, export on the old PC, use **Import JSON** on the new one and check local paths. |

## Back up and switch packages

1. If the old app runs, use **Settings → Settings File → Export saved settings**. Use **Export draft** separately for pending edits when available. **Backups can contain private tasks, groups, avatars, apps, paths and display IDs.** Keep them private. Avoid sharing the entire file online or with an AI assistant.
2. Exit from the tray. Paste `%LOCALAPPDATA%\WindowShelf` or `%LOCALAPPDATA%\Side.Taskbar` into File Explorer. Copy each existing folder in full to a safe location. Exit and back up any existing installation on the destination PC separately. Keep the old program files.
3. Extract the entire new `win-x64.zip` package into a new folder on a fixed local drive. Keep `Settings` and `Notices` and run the outer `Side.Taskbar.exe`. Run only one sidebar at a time. If your settings are already present, skip to the machine-specific checks.

### Move to another PC with one recent export

**Export saved settings** now includes available group rules, app membership and local tasks in the settings copy. It excludes window history. On the destination PC, open **Settings → Settings File → Import JSON**, review the paths and counts, select categories and confirm **Stage changes → Apply**. Each checked category is replaced in full. Missing and unchecked sections are preserved. If you only have an early Beta profile on the original PC, back it up, open the new version there, verify the data and export again.

## Migrate from Window Shelf in two steps

| Source | What it restores |
| --- | --- |
| Settings JSON exported by 1.1.4 | Layout, widths, hover and scrolling, display rules, themes, colors, fonts, language and tray content preferences. Selecting Local tasks only records the choice of widget. |
| `preferences.json` | Custom names, avatars, app membership rules, exclusions, group aliases, order, folding and custom expansion preferences. |
| `local-tasks.json` | Task text, order and completion. |

1. **Settings** — Open **Settings → Settings File → Import JSON**, select the old export, review it and choose **Stage changes → Apply**. Settings merge by field. Arrays are replaced. Existing groups and tasks remain intact when absent. Skip this step if you have no export.
2. **Groups and tasks** — On the same page, select **Import from Window Shelf**. Choose the folder directly containing either original file or its backup. Never overwrite the current `preferences.json` with the entire old file. Check the counts, select the categories to replace, choose **Stage changes → Apply** and confirm. When the folder has no custom groups, the groups box starts unchecked. The folder may still contain exclusions, aliases or ordering.

**Each checked category replaces its entire counterpart. Selecting an empty list clears that list.** Repeating an import does not append duplicate tasks. One original file is enough to restore that category. Missing and unchecked sections stay intact. If both copies have unique items, back up both, choose one as your starting point and recreate the other entries manually.

Folder import skips old layout fields, window history, individual window aliases, temporary window order and manual assignments. Membership rules require matching apps. Install missing apps, fonts and language packs separately.

### When only the old settings export remains

Look on the old computer, in the original Windows profile or in backups. The old export cannot reconstruct group membership or task text. If you cannot recover the files, rebuild them as follows.

- In **Settings → Groups → New group…**, name the group, select apps or enter executable names, add an optional avatar and choose **Save**. Use saved rules for future windows.
- In **Settings → Sidebar → Reserved area beside tray**, choose **Local tasks** and select **Apply**. Pin the sidebar open beside a vertical taskbar, reserve space and allow enough width. Click + to add each task and check completed items.

## Check links and settings on this PC

- **Start button** — A full legacy import skips DeckZ bindings and keeps the existing Tabbed Start path and button actions. Check paths after newer imports too. In **Settings → Desktop → Choose launcher…**, select the top-level `Tabbed.Start.exe` on a fixed local drive. Keep its `app` folder intact. New launchers declare their capabilities internally. Keep any marker files supplied with older packages. If an older sidebar rejects a newer launcher, update Side Taskbar first. Choose the left-click home and right-click Win+X actions independently and select **Apply**. The defaults open Windows Start and Win+X. A disabled Win+X page falls back to Windows.
- **Open the sidebar from Tabbed Start** — In Tabbed Start, go to **Settings → General → Side Taskbar → Open** and select the new `Side.Taskbar.exe`. Hold **Shift** while clicking **Open** to choose again. Tabbed Start stores this path separately.
- **Sign-in and permissions** — Disable old sign-in startup in the old app if enabled. Run the new app from its intended folder. Under **Settings → Desktop → Startup & Permissions**, select **Start when I sign in to Windows** and optionally **Start as administrator**. Choose **Apply Startup Settings** and confirm any prompt. New tasks default to a 30-second delay after sign-in. JSON does not update scheduled tasks. Check shortcuts and pins.
- **Changed program folder** — If a path mismatch is reported, open **Task Scheduler → Task Scheduler Library → `Side.Taskbar` → Properties → Actions**. Verify that this is your existing sidebar task. Edit **Program/script** to point to the new `Side.Taskbar.exe` and **Start in** to its folder, then recheck Settings. Leave tasks with an unexpected owner or structure untouched.
- **Displays and hotkeys** — Check scope, edge, view and reserved space per display in **Settings → Sidebar**. Changing PCs or ports can change display IDs. Test **Ctrl+Alt+F12** to pause and resume. The sidebar registers it on launch. Click the tray icon if there is a conflict. Check Tabbed Start shortcuts in its own settings.

## Verify or roll back

Open familiar apps and check membership, aliases and order. Check task text and completion. Exit and reopen to verify persistence. Test both Start actions and opening the sidebar from Tabbed Start. At the next sign-in, check that only the intended sidebar starts.

The import limit is 1 MiB. Cancel before staging or choose **Reload** to discard pending changes. Check for a wrong folder, damaged files, locks or concurrent edits if import fails. You can isolate one intact file in a separate folder and import that category.

After an interruption, restart the app to allow rollback. Keep the current files and backup if conflicts remain. For a full rollback, exit, set the current folder aside, restore the original data directory and run the previous program. Restore sign-in tasks, shortcuts and both app links separately.

---

[Project home](https://github.com/Zhy54/Side.Taskbar/blob/main/README.md)
