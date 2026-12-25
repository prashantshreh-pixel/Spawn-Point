# Spawn Point (Respawn Console Game Hub MVP)

A single-app **ASP.NET Core + Blazor WebAssembly + SignalR + PostgreSQL + MQTT** platform for operating modern console gaming lounges. Designed to run lean for **4–5 pods today** and scale cleanly to **multi-branch / 50+ pods** without rewriting core architecture.

## Highlights

- **Single-App Deployment**: One ASP.NET Core host serves REST APIs, the SignalR real-time hub, the IoT background automation worker, and the Blazor WebAssembly client (both Admin POS and Customer QR views).
- **Zero-Login Mobile Customer QR Portal**: Customers scan a pod's printed QR card (`/pod/{qrSlug}`) to view their live UTC countdown, receive 5-minute warnings, request `+30m` / `+1h` extensions, and order Drinks & Snacks straight to their active tab.
- **Real-Time Reception & Pantry POS**: Staff manage pods, start/extend/stop sessions, approve extension requests, and fulfill incoming F&B orders with live Web Audio chimes and SignalR updates.
- **Safe Console Automation (HDMI-CEC Rest Mode)**: On timer expiry, the stateless UTC background worker publishes `OFF` to the pod's **TV smart-plug** MQTT topic (`lounge/{branchId}/pod/{podId}/tv/power`). Turning off the TV triggers HDMI-CEC to put PS5/Xbox consoles safely into Rest Mode instead of hard-cutting console power.
- **Multi-Branch & Restart-Resilient by Design**: All core entities carry `BranchId` and `LocationId`, and active timers are evaluated strictly from UTC `ScheduledEndTimeUtc` stored in the database (`ISessionStateStore` is ready for Redis scale-out).

---

## Solution Architecture

```text
RespawnHub.sln
├── src/
│   ├── RespawnHub.Shared/      # Shared Enums, DTOs, ApiRoutes, LoungeHubConstants
│   ├── RespawnHub.Api/         # ASP.NET Core host, EF Core (PostgreSQL / InMemory), REST APIs, SignalR Hub
│   │   ├── Data/               # RespawnDbContext, Entities (Pod, GameSession, MenuItem, PodOrder, ExtensionRequest), Seeder
│   │   ├── Endpoints/          # Minimal API route groups (Pods, Dashboard, Sessions, ExtensionRequests, Menu & Orders)
│   │   ├── Hubs/               # LoungeHub (/hubs/lounge), ILoungeHubClient, group broadcast helpers
│   │   ├── IoT/                # MqttTopicFormatter, MqttPowerPublisher, SessionTimerLogic, SessionMonitorWorker
│   │   └── Services/           # DTO mapping, slug generation, prorated billing helpers
│   └── RespawnHub.Client/      # Blazor WebAssembly SPA (Admin POS + Customer QR Portal + Offline SVG QR Cards)
├── tests/
│   └── RespawnHub.Tests/       # xUnit suite (UTC timer expiry, 5-min warnings, extension math, MQTT formatting, contracts)
├── docker/mosquitto/           # Local dev Eclipse Mosquitto 2 broker config
└── docker-compose.yml          # Optional local PostgreSQL 16 + Eclipse Mosquitto 2 stack
```

---

## Core Operational & User Flows

### 1. Admin Reception & Pantry POS (`/admin` & `/admin/pods`)

```mermaid
flowchart LR
    A["/admin/pods\nCreate/Edit Pod"] --> B["Auto QR Slug & MQTT Topic\nOffline SVG QR Card Print"]
    B --> C["/admin\nLive Pod Floor Grid"]
    C --> D["Start (30m/1h/2h)\nExtend (+30m/+1h) / Stop"]
    E["Customer Extension Request"] -->|SignalR ExtensionRequested| C
    C -->|Approve / Decline| F["Extends UTC End Time\nBroadcasts CountdownSync"]
    G["Customer QR F&B Order"] -->|SignalR OrderReceived + Chime| H["Pantry Queue\nPending -> Preparing -> Delivered"]
```

- **Pod Management (`/admin/pods`)**: Full CRUD for pods (`BranchId`, `LocationId`, `Name`, `ConsoleType`, `HourlyRate`, `QrSlug`, `MqttTopic`, `Status`), automatic unique `QrSlug` and default `lounge/{branchId}/pod/{podId}/tv/power` topic generation, inline offline SVG QR previews (`Net.Codecrete.QrCodeGenerator`), and one-click single or batch printable QR cards (`@media print`).
- **Reception Dashboard (`/admin`)**: Multi-branch selector, SignalR connection status badge, chime mute/unmute toggle, live 1-second pod countdown cards synced to server UTC time, pending customer extension approval queue, and real-time Pantry F&B order queue with unread counter and audio alert chimes.

### 2. Mobile-First Customer QR Flow (`/pod/{qrSlug}`)

```mermaid
flowchart TD
    S["Scan Pod QR Card\n/pod/{qrSlug} (No Login)"] --> Q["GET /api/pods/qr/{qrSlug}\nJoin SignalR Pod Group"]
    Q --> C{Active Session?}
    C -- No --> I["Pod Available / Maintenance View\nBrowse-Only Menu Preview"]
    C -- Yes --> L["Live Giant UTC Countdown\n& Running Tab Total"]
    L --> W["<= 05:00 Remaining\n5-Min Alert Banner"]
    L --> X["Tap +30m / +1h Extend\nPending -> Approved / Declined"]
    L --> M["Browse Drinks & Snacks\nAdd to Active Tab"]
    M --> O["Live Order Status Tracker\nPending -> Preparing -> Delivered"]
```

- Dedicated clean `CustomerLayout` with **no admin navigation** and **no login barrier**.
- Automatically transitions from idle to live session view the instant reception starts a session on the pod.

### 3. Safe Console Automation & Stateless UTC Timer Flow

```mermaid
sequenceDiagram
    participant DB as Database (UTC End Time)
    participant W as SessionMonitorWorker
    participant Hub as SignalR LoungeHub
    participant MQTT as MQTT Broker (TV Smart Plug)
    participant TV as TV -> HDMI-CEC -> Console

    loop Every PollIntervalSeconds (default 1s)
        W->>DB: Load Active GameSessions + Pods
        alt 00:00 < Remaining <= 05:00 (not yet warned)
            W->>DB: FiveMinuteWarningSent = true, PodStatus = EndingSoon
            W->>Hub: Broadcast FiveMinuteWarning (Branch + Pod groups)
        else Remaining <= 00:00
            W->>DB: SessionStatus = Completed, ActualEndTimeUtc = utcNow, PodStatus = Available
            W->>MQTT: Publish "OFF" to lounge/{branchId}/pod/{podId}/tv/power (QoS 1)
            MQTT->>TV: Power off TV smart plug -> HDMI-CEC enters Console Rest Mode
            W->>Hub: Broadcast PodStatusChanged (Branch + Pod groups)
        end
        W->>Hub: Periodic CountdownSync (default every 5s)
    end
```

- **Restart Resilience**: Timers are never stored solely in process memory. On every tick (including immediately on startup), `SessionMonitorWorker` evaluates `ScheduledEndTimeUtc - utcNow` from persistent storage, so overdue sessions are expired automatically after any restart.
- **Broker Resilience**: If no local MQTT broker is running (or `Mqtt:Enabled` is `false`), `MqttPowerPublisher` logs a warning and continues without crashing the host or timer loop.

---

## REST API & SignalR Overview

### REST Endpoints

| Area | Method & Route | Description |
| :--- | :--- | :--- |
| **Dashboard** | `GET /api/dashboard?branchId=` | Full reception snapshot (branches, pods with active sessions/tabs, orders, pending extensions) |
| **Pods** | `GET /api/pods?branchId=` / `GET /api/pods/{id}` | List or fetch pods with active session & tab totals |
| **Pods** | `POST /api/pods` / `PUT /api/pods/{id}` / `DELETE /api/pods/{id}` | Create (auto QR slug & MQTT topic), update, or delete idle pod |
| **Customer QR** | `GET /api/pods/qr/{qrSlug}` | Public pod state, active UTC session, tab breakdown, orders, extensions, and branch menu |
| **Customer QR** | `POST /api/pods/qr/{qrSlug}/extension-requests` | Submit `+30m` / `+1h` customer extension request |
| **Sessions** | `POST /api/sessions/start` | Start timed session on an available pod |
| **Sessions** | `POST /api/sessions/{sessionId}/extend` | Extend active session, prorate hourly rate, re-arm 5-min warning if `> 5m` |
| **Sessions** | `POST /api/sessions/{sessionId}/end` | Complete or cancel active session and free the pod |
| **Extensions** | `GET /api/extension-requests?branchId=` | List extension requests |
| **Extensions** | `POST /api/extension-requests/{id}/approve` / `decline` | Approve (extends session) or decline a pending request |
| **Menu & Orders** | `GET /api/menu?branchId=` | Fetch branch Drinks & Snacks menu |
| **Menu & Orders** | `GET /api/orders?branchId=` / `POST /api/orders` | List orders or place a new order against an active session tab |
| **Menu & Orders** | `PATCH /api/orders/{orderId}/status` | Advance order status (`Pending` → `Preparing` → `Delivered` / `Cancelled`) |

### SignalR Hub (`/hubs/lounge`)

- **Client → Server Group Methods**: `JoinBranchGroup(branchId)`, `LeaveBranchGroup(branchId)`, `JoinPodGroup(podId)`, `LeavePodGroup(podId)`
- **Server → Client Events**: `PodStatusChanged`, `CountdownSync`, `FiveMinuteWarning`, `OrderReceived`, `OrderStatusChanged`, `ExtensionRequested`, `ExtensionResolved`

---

## Running & Testing Locally

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/) (`10.0+`)
- Optional: Docker & Docker Compose (only if running PostgreSQL 16 and Eclipse Mosquitto 2 locally)

### 1. Zero-Config Local Development (EF Core InMemory)

Development mode defaults to `Database:UseInMemory = true` and seeds branch `"main"` (`floor-1`) with **5 console pods** and **10 Drinks & Snacks items** automatically:

```bash
dotnet restore RespawnHub.sln
dotnet run --project src/RespawnHub.Api/RespawnHub.Api.csproj
```

Then open:
- **Landing Hub**: `http://localhost:5080/`
- **Admin Reception & Pantry POS**: `http://localhost:5080/admin`
- **Pod Manager & Printable QR Cards**: `http://localhost:5080/admin/pods`
- **Sample Customer QR View**: `http://localhost:5080/pod/pod-1-ps5`

### 2. Optional: Running with Local PostgreSQL & MQTT (Docker)

Set required environment variables in a local untracked `.env` file (excluded by `.gitignore`) or in your shell before starting containers:

```bash
# Example environment variables (supply your own local values — never commit .env)
export POSTGRES_DB=respawnhub
export POSTGRES_USER=<your-postgres-user>
export POSTGRES_PASSWORD=<your-postgres-password>

docker compose up -d
```

Configure the API to use PostgreSQL via environment variables or .NET User Secrets (`dotnet user-secrets`):

```bash
export Database__UseInMemory=false
export ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=${POSTGRES_DB};Username=${POSTGRES_USER};Password=${POSTGRES_PASSWORD}"

# Optional MQTT settings (override as needed for your broker)
export Mqtt__Host=localhost
export Mqtt__Port=1883
export Mqtt__Enabled=true
# export Mqtt__Username=<your-mqtt-user>
# export Mqtt__Password=<your-mqtt-password>

dotnet run --project src/RespawnHub.Api/RespawnHub.Api.csproj
```

### 3. Build & Run Unit Tests

```bash
dotnet build RespawnHub.sln
dotnet test RespawnHub.sln --verbosity normal
```
