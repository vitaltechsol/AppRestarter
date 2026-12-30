# AppRestarter

AppRestarter is a Windows application designed to allow you to remotely start, stop, restart and monitor applications on other PCs via a client/server model. 
It also allows you to shut down or restart remote PCs.

Start applications in a specific order using time delays.

AppRestarter gracefully stops the target application before restarting it, ensuring a clean restart process.  
If the application is frozen or unresponsive, AppRestarter can forcefully terminate it.

The application includes **Apps** and **PCs** navigation tabs, allowing you to manage applications and remote PCs separately.

<img width="782" height="497" alt="image" src="https://github.com/user-attachments/assets/7ced1e26-fa30-4c19-8fa7-452e321e6e0a" />
<img width="776" height="478" alt="image" src="https://github.com/user-attachments/assets/900650ee-89ac-4f04-a606-97eead98f40f" />

## Web Client
<img width="979" height="653" alt="image" src="https://github.com/user-attachments/assets/98089558-67f3-4624-b4ba-c7462cf734b3" />

---

## Features

* Start or stop applications remotely or locally.
* Start application in a specific order.
* Monitor the status of running applications (on local and remote PCs).
* Delayed auto-start of applications on initial launch.
* Create groups to start/stop groups of applications.
* Create routines to automate multi-step tasks (start apps, wait, send keys, click buttons, run script files).
* Add remote PCs and perform **Shutdown** and **Restart** commands.
* **Automatically discovers** other PCs on the LAN that are running AppRestarter.
* **Auto-configures Windows Firewall** rules on first launch (when run as administrator).
* Web browser (Web UI) enabled.
* Keep logs of actions performed.
* Lightweight and easy to deploy.
* Supports optional auto-start with Windows.
* Supports start-minimized mode.

---

## Requirements

* Windows 10 or newer
* Application must be installed and accessible from the specified path.
* To use **remote restart**, **shutdown**, or **restart PC** features, the remote machine must also be running AppRestarter.

---

## Installation & Setup

### 1. Download
Download the ZIP and extract it:  
https://github.com/vitaltechsol/AppRestarter/releases

### 2. Deployment
You must run **AppRestarter** on:

* The **remote PC** (where the applications actually run)
* The **local PC** (the controller)

### 3. Run AppRestarter as Administrator
To stop/start elevated applications or send shutdown/restart commands:

1. Right-click the EXE  
2. Choose **Properties → Compatibility**  
3. Check **Run this program as administrator**

### 4. Windows Defender Firewall

AppRestarter **automatically adds the required firewall rules** the first time it runs as administrator — no manual steps needed.

The following rules are created automatically:

| Rule | Protocol | Port(s) | Purpose |
|------|----------|---------|---------|
| AppRestarter | TCP | 2024, 8090 | App control + Web UI |
| AppRestarter UDP | UDP | 2026 | LAN PC discovery |

> If AppRestarter is **not** running as administrator, the rules cannot be added automatically. In that case, add them manually:
>
> 1. Open *Windows Defender Firewall with Advanced Security*
> 2. Select **Inbound Rules → New Rule**
> 3. **Rule 1:** TCP → ports `2024, 8090` → Allow → name it `AppRestarter`
> 4. **Rule 2:** UDP → port `2026` → Allow → name it `AppRestarter UDP`

---

## The New Navigation System

AppRestarter provides two main tabs on the left sidebar:

### **Apps**
This tab shows:
- Your configured applications  
- Group buttons  
- App/group restart and stop actions

This is where you manage **application-level operations**.

---

### **PCs**
This tab shows:
- All remote PCs you’ve added  
- A special **[All PCs]** button that can shut down or restart every PC at once  
- Per-PC shutdown/restart options  
- Context menu options (right-click)

This tab handles **PC-level power control**.

---

## Adding Remote PCs

To send shutdown/restart commands or restart remote applications, you must add PCs to AppRestarter.

### PC Auto-Discovery

When AppRestarter starts it advertises itself on the local network (UDP port 2026). Any other machine on the same subnet running AppRestarter will respond, so you rarely need to type an IP address manually.

> **Requirement:** Both PCs must be running AppRestarter and on the same LAN subnet.

### To Add a PC

1. Switch to the **PCs** tab
2. Click **Add New PC**
3. The dialog automatically scans your network and lists any discovered PCs at the top
4. **Click a discovered PC** to instantly fill in the Name and IP — then click **Save**
5. If the PC doesn't appear, click **Rescan** to try again
6. Or skip discovery and type the **PC Name** and **IP Address** manually in the fields below, then click **Save**

This creates an entry under the `Systems` node in `applications.xml`.

### Editing or Removing a PC
Right-click any PC button:
- **Edit** – change name or IP  
- **Delete** – remove the PC from the config  
- **Shutdown**  
- **Restart**

### PC Power Controls
From the **PCs** tab:

| Action | How |
|--------|-----|
| Shutdown a PC | Click the PC button |
| Restart a PC | Right-click → Restart |
| Shutdown ALL PCs | Click **[All PCs]** or right-click |
| Restart ALL PCs | Right-click **[All PCs]** |

A confirmation modal always appears to prevent accidental shutdowns.

---

## Adding & Configuring Applications

In the **Apps** tab:

### Configure New Applications

Click **Add New App**.

> **Remote apps:** when you pick a remote PC, the form lists the apps already registered on that PC (**Select App**) instead of asking for a path. AppRestarter stores a *reference* to the remote app (in `remote-apps.xml`) and keeps its name, process name and path up to date from the remote PC, so renames on the remote PC are picked up automatically. Add the app on the remote PC first, then reference it from the controller PC.

<img width="474" height="358" alt="image" src="https://github.com/user-attachments/assets/0228583c-eda1-4bed-975b-13481e457235" />


Fields:

| Field | Description |
|--------|-------------|
| **Seelect PCP** | Select the remote PC (leave this pc selected if local) |
| **Application Name** | Friendly name |
| **Application Path** | Full path to `.exe` (local or remote!) |
| **Process Name (Optional)** | Needed only if the app runs in background or path is unknown |
| **Auto-start app after X seconds** | Delay before auto-start on AppRestarter launch |
| **Auto-start minimized** | Starts app minimized |
| **Don't warn** | Skips confirmation modal |
| **Group** | Assigns app to a group |

---

## Process Name (Optional)

Process Name is **optional** and used only when:
- The application runs as a background process  
- The executable path isn’t enough to identify the process  
- Multiple paths share similar names  

How to find Process Name:

1. Press **Ctrl + Shift + Esc**
2. Go to **Details**
3. Locate the process (e.g. `notepad.exe`)
4. Enter only **notepad** in the Process Name field

---

## Groups

AppRestarter supports application grouping for batch operations.

### Creating a Group

1. Add or edit an application
2. Open the **Manage Groups** dialog
3. Add new group name(s)

### Assigning Applications to a Group

- When adding/editing an app, you can assign it to multiple groups using the checklist  
- Check the boxes for all the groups the application should belong to  
- Leave all boxes unchecked to leave the application unassigned  

### Using Groups

- Clicking a group button restarts **all apps in that group**  
- Right-click → **Stop** stops them all  
- Right-click → **Rename** allows you to rename the group  
- Right-click → **Disable Warning** disables the confirmation prompt when restarting the group  
- Groups also appear in the **web interface**

---

## Routines

Routines let you automate multi-step tasks like starting apps in order, waiting for them to load, and sending keyboard shortcuts or mouse clicks.

### Creating a Routine

1. Switch to the **Routines** tab
2. Click **Add Routine**
3. Give your routine a name
4. Click **Add Step** to add actions

### Routine Steps

Each step can have:

**Wait Conditions** (optional):
- **Wait X seconds** – pause before the action
- **Wait for app to run** – wait until an app starts

**Action** (choose one):
- **Start/Restart/Stop** – control an app
- **Keyboard Shortcut** – send keys (e.g., Ctrl+F5)
- **Click Area** – click at specific screen coordinates
- **Minimize** – minimize an app window
- **Run Script File** – run a `.bat` / `.cmd` script (see below)

Apps in the **Target** and **Wait for app to run** lists show the PC they live on, e.g. `Notepad (This PC)` or `SimHaptic (SIM-PC-26)`. Local apps and remote app references are listed together without duplicates.

### Run Script File

Runs a script file on the PC that is executing the routine.

1. In the step dialog, set **Action Type** to **Run Script File**
2. Click **...** and browse to the script (`.bat` or `.cmd`; other files can be chosen with the *All files* filter)
3. Save the step. The full path to the file is stored with the step.

When the routine runs, the script starts in a normal window with its own folder as the working directory. The routine **waits for the script to finish** before moving to the next step, then logs the exit code. Cancelling the routine kills the script. If the file is missing, the problem is logged and the routine continues.

> A script that waits for input (for example one that uses `pause`) holds up the routine until its window is closed. Scripts always run on the PC running the routine, not on a remote PC.


### Click Actions

For Click Area actions:

1. Enter X and Y screen coordinates, or
2. Click **Record Position** and press **R** to capture your mouse position
3. (Optional) Give the click a name like "Click Start button"
4. Check **Double-Click** if needed

### Testing Steps

Before saving, click **Test Step** to make sure it works correctly.

### Running Routines

- Click a routine button to run it
- Check the logs to see what's happening
- Routines work on both the desktop and web interface

### Remote Routines

You can run routines on other PCs:

1. Click **Add Routine**
2. Choose **Remote Routine Reference** and select a PC from the dropdown
3. The routines on that PC are loaded into the list on the same form — pick one
4. The routine runs on the remote PC, not local

---

## Restart/Stop Applications

- To restart an application, simply click its button.
- To stop an application, right-click and select **Stop**.
- To restart a group, click the group button.
- To stop a group, right-click the group button and select **Stop**.
- To add or edit applications, right-click and select **edit**
- To change the order of the applications, right-click and select **Move to first**, **Move up** or **Move down**

---

## Application Status

AppRestarter shows the status of each application:
- **Green** – aplication is running.
- **Red** – application was started, but now it is not running.
- **Yellow** – application is starting with a delay.
- **Gray** – application has not been started, or remote PC is offline.

Status updates every 3 seconds

---

## Using the Web Interface

AppRestarter includes a built-in web UI.

Access it at: http://<local-ip>:<WebPort>
For example `http://192.168.1.123:8090`.
* Note that AppRestarter must run as administrator for this work.
* You can change the web port in Settings

## Settings

- **App Port**  
  The TCP port used by the AppRestarter server for communication between local and remote clients.  
  Default: `2024`

- **Web Port**  
  The port the built-in web UI version runs on.  
  Access the web UI by visiting `http://<your-ip>:<WebPort>` in a browser.  
  Default: `8090`

- **Auto Start with Windows**  
  If set to `true`, AppRestarter will configure itself to run automatically when Windows starts.  
  This is done using a Windows Scheduled Task so that the program can also run with administrator rights if required.  
  Default: `true`

- **Start Minimized**  
  If set to `true`, AppRestarter will start minimized when launched.  
  This is useful when running at startup so the application doesn't pop up in front of the user.  
  Default: `false`

- **Font Size**  
  Allows you to change the global text size for the application interface (options: 9, 10, 12, 14).  
  Default: `10`

- **Reset Window Position**  
  AppRestarter remembers the size and position of its window. If the saved position is off screen at startup, for example because a monitor was disconnected, the window opens on the main screen instead.  
  This button puts the window back to its default size in the center of the main screen.  
  If you can't reach the window at all, close AppRestarter, delete the `MainFormLeft` and `MainFormTop` lines from `applications.xml`, and start it again.


## Notes

* The application uses XML to store app configurations.
* You can edit or delete entries directly from the Add/Edit form.
* Logs are displayed line by line in the UI.

---

For any issues or suggestions, please open an issue.
