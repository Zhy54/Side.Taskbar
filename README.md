<img src="images/Side.Taskbar.png" width="64" alt="">

# Side Taskbar

**English** · [简体中文](README.zh-CN.md) · [日本語](README.ja-JP.md) · [한국어](README.ko-KR.md) · [Download for Windows x64](https://github.com/Zhy54/Side.Taskbar/releases)

Side Taskbar puts your open windows along either edge of the screen. Keep just the icons in view, reveal titles as needed or pin the full list open.

| Compact | Pinned | Reading |
| :---: | :---: | :---: |
| <img src="images/shelf-compact-en.png" alt="The Word icon shows a count of two" width="110"> | <img src="images/shelf-wide-en.png" alt="The wide sidebar shows window titles and groups" width="356"> | <img src="images/shelf-reading-en.png" alt="The Word icon stays in place beside two clickable document titles" width="356"> |

With two Word windows open, hover over Word in Reading view to pick Trip itinerary or Packing list directly.

## Install and get started

1. On Windows 11 x64, open Releases and choose the package ending in `win-x64.zip` under Assets. GitHub’s automatic Source code archives contain no executable.
2. Exit Window Shelf or the previous Side Taskbar. Extract the entire archive to a fixed local drive. Keep `Settings` and `Notices` alongside the top-level `Side.Taskbar.exe` and run it. The app is unsigned and requires .NET Framework 4.8. The Settings runtime is bundled. You can use the sidebar without Windhawk.
3. Open **⋯ → Settings…** or right-click the tray icon to find Settings. Click the tray icon or press **Ctrl+Alt+F12** to pause or resume. Right-click opens the menu, which also lets you exit.

## Switch, arrange and close windows

| Gesture | Result |
| --- | --- |
| Click a window row | Bring it forward, restore it if minimized, or minimize it if already active. |
| Double-click the same row or middle-click | Double-click to minimize. Middle-click to maximize. |
| Drag a group or window | Reorder groups or arrange windows within a group. |
| Right-click a window | Give it a sidebar alias or use **Show on Other Display** to move it. An alias leaves the filename intact. Clear it to restore the live title. |
| Hover and click × | A window row targets one window. **The group header targets all members**, even on other pages. Move off × before releasing to cancel. Apps can still prompt to save or minimize to the tray. |

## Keep important windows in view

Choose a default view or configure each display under **Settings → Sidebar**. The pin button affects only the current display. Click it again to restore the previous view.

| View | Behavior |
| --- | --- |
| Pinned | Keep titles visible. Click a group to expand or fold it. Hover over a folded group to preview its windows. Expand all, fold all or recall your own combination. |
| Hover | Expand on entry and collapse on exit, with separate delays. |
| Compact | Keep the icon column visible. Click a group icon to pick a window. |
| Reading | Keep icons in place and show the current title with 0, 2, 4 or 6 neighbors. Hover over a group to get one clickable title per window. |

Compact and Reading have separate positions for ×. Place it on the left, on the right or between icon and title. Navigation starts in pages. With continuous scrolling, drag the scrollbar or set each wheel step to 0.1–10 pages.

### Group windows from different apps

Put a Word itinerary, an Excel budget and a PowerPoint route map in one Trip planner group. Outlook stays separate. The budget is on the secondary display, so its row has a different background and the group header uses both colors.

| Custom colors · mint on the second display | Mist Blue · Night · blue on the second display |
| :---: | :---: |
| <img src="images/shelf-office-en.png" alt="Trip planner combines three apps and has a split header because Excel is on a second display" width="335"> | <img src="images/shelf-night-en.png" alt="The dark theme keeps the same grouping and marks the budget row in blue" width="335"> |

Under **Settings → Groups → New group…**, choose running apps, enter executable names or use the Office preset. You can add an avatar. Saved rules apply to newly opened windows. Exclude particular apps or disable grouping altogether. Customize counts, background tints and edge markers.

Right-click a window to assign it temporarily, detach it or return to automatic grouping. Temporary assignments end when the window closes or the sidebar exits. Dissolving a group leaves its windows open.

## Find windows across displays

The footer switches between this display, all displays and a particular display. Enter words separated by spaces to match titles, aliases, apps, executable names or groups. Results include windows matching all terms across all displays. Clear the search to restore the previous scope. The magnifier at the top opens Windows Search.

Search for “budget” in the footer. The scope changes to All and both budgets appear. The mint row identifies Trip budget on the secondary display.

<img src="images/shelf-search-en.png" alt="Home budget on the primary display and Trip budget on a mint background on the secondary display" width="350">

By default the primary display lists all windows. For each display choose **All windows**, **This display only** or **Off**, then set the edge, view and reserved space. Secondary windows have a distinct tint. Groups spanning displays use two colors. If you turn off every sidebar, reopen Settings from the tray.

## Taskbar, calendar and tasks

Dock independently or cover the app area of a vertical taskbar on the same edge while leaving the Windows tray and clock accessible. A horizontal taskbar can stay in place. Reserving space keeps maximized windows clear of the pinned width or the narrow column. A temporary expansion can overlap content. The independent column width applies only when docked separately.

Pin the sidebar open beside a vertical taskbar and reserve space. Choose **Settings → Sidebar → Reserved area beside tray**. If space is tight, the sidebar fills the gap with its background color.

| Calendar · Warm Paper | Local tasks · Graphite |
| :---: | :---: |
| <img src="images/shelf-calendar-en.png" alt="Calendar with month navigation and today highlighted" width="287"> | <img src="images/shelf-tasks-en.png" alt="Trip checklist with two completed and four remaining tasks" width="287"> |

- **Calendar** — Use the arrows or mouse wheel to change months. Click the month heading to return to this month.
- **Local tasks** — Click + to add, the box to mark complete or the text to edit or delete. Scroll or page through longer lists. All displays share the same tasks.

## Appearance and settings files

**Appearance** controls fonts, icons, row height, indentation and colors. English and Simplified Chinese are built in. You can load custom language packs. Under **Themes**, create, duplicate, rename or delete palettes. Switch manually, follow Windows app or system colors, or set a schedule.

Choose **Apply** to save the draft or **Reload** to discard pending edits. Groups save separately and exclusions take effect immediately. **Settings File** lets you import, edit and export JSON. To change just the width, enter `{"ExpandedWidth":360}` in **Paste changes**. Per-display overrides take precedence. Review group data, private tasks and local paths before sharing exports.

## Start button and sign-in

Left-click opens Windows Start and right-click opens Win+X by default. To use [Tabbed Start](https://github.com/Zhy54/Tabbed.Start), select the outer `Tabbed.Start.exe` under **Settings → Desktop**. Choose the home and Win+X actions independently and select **Apply**. If the Win+X page is disabled, right-click opens the Windows menu.

Under **Desktop → Startup & Permissions**, select **Start when I sign in to Windows**. Choose **Start as administrator** if you need to manage elevated windows. Select **Apply Startup Settings** and confirm any Windows prompt. The permission change takes effect at the next sign-in.

## Project and license

Side Taskbar succeeds [Window Shelf](https://github.com/Zhy54/window-shelf) and uses the [Unlicense](LICENSE). The package’s `Notices` folder contains third-party licenses and notices. This project is independent of Microsoft and Windhawk.

---

[Upgrade and migrate settings](https://github.com/Zhy54/Side.Taskbar/blob/update/migration/README.md)
