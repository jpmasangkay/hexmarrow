# Hexmarrow

A 2D top-down dungeon crawler built with **Unity** and **Universal Render Pipeline (URP 2D)** featuring procedural room decoration, dynamic 2D lighting & atmosphere, dynamic sorting, interactive traps, and custom player/enemy mechanics.

---

## 🌟 Key Features

- **2D URP Lighting & Atmosphere**: Advanced 2D dynamic lighting using URP 2D Light profiles (`TorchFlicker`, `RoomLightProfile`, `DungeonAtmosphere`).
- **Dynamic Y-Sorting**: Smooth sprite depth sorting (`DynamicYSort`) for 2D top-down perspective.
- **Procedural Dungeon Room Decorator**: Automatic room layout generation and prop placement (`DungeonRoomDecorator`, `PoissonDiskSampler`).
- **Room State Controller**: Dynamic room management and state tracking (`RoomStateController`).
- **Enemy & Combat Mechanics**: AI awareness detection (`EnemyAwareness`), enemy movement, and pathing (`Enemy`).
- **Interactive Traps & Pickups**: Animated spike traps (`SpikeTrap`), coin collection (`Coin`), prop sway (`PropAmbientSway`), and audio/visual pickup feedback (`PickupFeedback`).
- **Camera Follow System**: Smooth target tracking with deadzone damping (`CameraFollow`).

---

## 📁 Repository Structure

```
Hexmarrow/
├── Assets/
│   ├── Animations/            # Player, Enemy, Trap & Prop Animations
│   ├── Assets/                # Dungeon Tale, GiLight2D & LutLight2D asset packs
│   ├── Editor/                # Custom Unity Editor tools & generators
│   ├── Scenes/                # Dungeon & tutorial test scenes
│   ├── Scripts/               # C# Game scripts (Player, Enemy, Room & Lighting controllers)
│   └── Settings/              # URP 2D Renderer & Input System settings
├── Packages/                  # Unity Package Manager manifest & dependencies
├── ProjectSettings/           # Unity project settings (Tag, Layer, Physics2D, Quality, etc.)
├── .gitattributes             # Git LFS & line ending definitions
├── .gitignore                 # Unity workspace git ignore rules
└── README.md                  # Project documentation
```

---

## 🚀 Getting Started

### Prerequisites

- **Unity 2022.3 LTS** (or compatible version with URP 2D support).
- **Git** with **Git LFS** enabled.

### Cloning the Repository

Because this repository uses **Git LFS** for large binary assets (textures, audio, animations, models), make sure to clone with Git LFS installed:

```bash
# Ensure Git LFS is initialized on your system
git lfs install

# Clone the repository
git clone https://github.com/jpmasangkay/hexmarrow.git
cd hexmarrow

# Pull LFS assets (if needed)
git lfs pull
```

### Opening in Unity

1. Open **Unity Hub**.
2. Click **Add** -> **Add project from disk**.
3. Select the `Hexmarrow` repository directory.
4. Launch the project using the recommended Unity version.
5. Open `Assets/Scenes/PlayerTutorial.unity` to run the sample scene.

---

## 🛠️ Git & LFS Configuration

This repository excludes Unity's auto-generated `Library/`, `Logs/`, `Temp/`, `UserSettings/`, and `Build/` folders to keep repository size minimal. All binary asset files (`.png`, `.psd`, `.ase`, `.wav`, `.mp3`, `.fbx`, etc.) are tracked via **Git LFS**.

---

## 📄 License

All rights reserved.
