# Drone Model Specifications

The PATR project simulates **seven distinct drone types** representing modern unmanned aerial warfare and support doctrines. Each drone possesses specific physical dimensions, aerodynamic configurations, payload mounts, radio systems, and tactical roles.

---

## 1. Comprehensive Drone Specifications Matrix

| Drone Type | Aerodynamic Class | Real Wingspan / Frame Size | Propulsion & Rotors | Camera / Sensor Mount | Weapon / Mission Payload | Tactical Mission |
|---|---|---|---|---|---|---|
| **Kamikaze** | Multirotor (FPV Quad) | 0.68 m span (10" frame) | 4 brushless motors, 4× 3-blade 5" props ($r=0.127\,\text{m}$) | Fixed nose camera ($+25^\circ$ upward tilt) | Underslung PG-7V style shaped-charge RPG warhead | Precision terminal dive strike on confirmed fortifications/armor |
| **Recon** | Fixed-Wing Twin-Boom Pusher | 2.70 m wingspan | Single rear pusher motor, 2-blade prop ($r=0.24\,\text{m}$) | Ventral 2-axis EO gimbal ball ($-10^\circ$ downward tilt) | High-resolution EO/IR reconnaissance camera ($14^\circ$ HFOV) | Long-endurance orbit, multi-pass target detection & intelligence |
| **Relay** | Multirotor (Hexacopter) | 1.66 m span ($r_{\text{arm}}=0.62\,\text{m}$) | 6 brushless motors, 6× 2-blade props ($r=0.21\,\text{m}$) | Downward situational nav cam ($0^\circ$ tilt) | 0.4m omni mast, 4 sector patch antennas, transponder box | Airborne radio relay, extending GCS line-of-sight & link budget |
| **Logistics** | Multirotor (Heavy Quad) | 2.30 m span ($r_{\text{arm}}=0.82\,\text{m}$) | 4 heavy-lift motors, 4× 2-blade props ($r=0.33\,\text{m}$) | Forward nav cam ($0^\circ$ tilt) | Rigid underslung cargo pod ($0.36 \times 0.26 \times 0.50\,\text{m}$) with tie-downs | Frontline ammunition and battery resupply shuttles |
| **Bomber** | Multirotor (Heavy Hexa) | 2.16 m span ($r_{\text{arm}}=0.78\,\text{m}$) | 6 high-torque motors, 6× 2-blade props ($r=0.30\,\text{m}$) | Ventral optical bomb-sight gimbal | Ventral drop rack with 4 finned free-fall mortar/HE bombs | Repeated tactical loitering bombardment |
| **Interceptor** | Multirotor (Aero Quad) | 0.60 m span ($r_{\text{arm}}=0.19\,\text{m}$) | 4 high-RPM racing motors, 4× 3-blade props ($r=0.10\,\text{m}$) | Aerodynamic nose seeker dome ($+15^\circ$ tilt) | Kinetic impact / proximity fragmentation charge | High-speed swarm interceptor countering enemy UAVs |
| **Decoy** | Fixed-Wing Delta Wing | 1.50 m wingspan | Single rear pusher motor, 2-blade prop ($r=0.14\,\text{m}$) | Fixed forward terrain-clearance camera ($-5^\circ$ tilt) | Corner radar reflector & RF signature booster | Electronic signature spoofing to saturate enemy air defenses |

---

## 2. In-Depth Engineering & Geometric Breakdown

### 2.1 Kamikaze (`DroneType.Kamikaze`)
* **Role**: Terminal precision kinetic strike.
* **Airframe Geometry**:
  - True-to-scale 10-inch carbon fiber "Deadcat" / true-X frame ($arm = 0.215\,\text{m}$, total span $0.68\,\text{m}$).
  - Two crossed $3\,\text{K}$ weave carbon fiber arms ($28\,\text{mm}$ width, $6\,\text{mm}$ thickness).
  - Upper and lower carbon plates ($75 \times 160\,\text{mm}$) separated by 4 CNC aluminum standoffs.
  - Underslung RPG-7 warhead assembly ($0.45\,\text{m}$ total length, shaped-charge cone with contact standoff fuse).
* **Propulsion**:
  - 4× high-KV brushless outrunner motors with anodized aluminum bells.
  - 4× 3-blade polycarbonate propellers ($5.0''$ pitch, $0.127\,\text{m}$ radius), configured in counter-rotating pairs (motors 0 & 2 CW, 1 & 3 CCW).
* **Camera Mount**:
  - Nose-mounted micro CCD/CMOS FPV camera with wide-angle lens.
  - **Camera Tilt**: Set to **$+25.0^\circ$ up-tilt** relative to the fuselage plane. This allows the pilot / terminal guidance system to maintain horizon and target visibility while the multirotor aggressively pitches forward during high-speed forward flight ($30^\circ$–$40^\circ$ nose-down).
* **Avionics & RF**:
  - Rear-mounted circularly polarized cloverleaf / lollipop VTX antenna.
  - High-intensity rear red strobe navigation light ($0.008\,\text{m}$ diameter) flashing at $1.1\,\text{Hz}$ with randomized phase.

---

### 2.2 Reconnaissance (`DroneType.Recon`)
* **Role**: Tactical wide-area intelligence, surveillance, and target acquisition (ISTAR).
* **Airframe Geometry**:
  - Twin-boom pusher monoplane constructed from composite fiberglass/carbon (wingspan $2.70\,\text{m}$, fuselage length $1.20\,\text{m}$).
  - High-wing configuration with $3.0^\circ$ dihedral for inherent lateral roll stability.
  - Wing panels: $1.30\,\text{m}$ chord panel per side with cambered aerofoil and rounded leading edge.
  - Twin cylindrical tail booms ($0.022\,\text{m}$ diameter) extending $1.20\,\text{m}$ rearward to dual vertical stabilizers and an elevated horizontal tailplane.
* **Propulsion**:
  - Single low-noise rear brushless pusher motor housed in an aerodynamic nacelle with spinner cone.
  - 2-blade pusher propeller ($0.24\,\text{m}$ radius).
* **Optical & Sensor Payload**:
  - Ventral spherical gyro-stabilized gimbal sphere ($0.13\,\text{m}$ diameter) with dual optical glass aperture located below the nose.
  - Optical axis pre-tilted **$-10.0^\circ$ down-tilt** for ground scanning.
  - Sensor model: Narrow $14.0^\circ$ horizontal field of view (HFOV), capturing $640 \times 640\,\text{px}$ reconnaissance frames with realistic $1.5^\circ$ Gaussian pointing jitter ($\sigma_{\text{pointing}}$).
* **Navigation Lighting**:
  - Port (left) wingtip red navigation beacon.
  - Starboard (right) wingtip green navigation beacon.
  - Tail vertical stabilizer white anti-collision strobe beacon.

---

### 2.3 Relay (`DroneType.Relay`)
* **Role**: Airborne radio retransmission node and battlefield network bridge.
* **Airframe Geometry**:
  - Heavy hexacopter airframe with 6 radial arms configured at $60^\circ$ intervals ($arm = 0.62\,\text{m}$, total span $1.66\,\text{m}$).
  - Rigid dual-plate carbon center hub ($0.20\,\text{m}$ radius) with weather-sealed electronics dome.
  - Elevated GNSS mast with dual patch antennas.
  - Tall tubular carbon landing skids ($0.35\,\text{m}$ height clearance) to protect ventral communications equipment.
* **Communications & RF Payload**:
  - Underslung RF electronics bay ($0.20 \times 0.12 \times 0.24\,\text{m}$).
  - Central vertical omnidirectional dipole antenna mast ($0.40\,\text{m}$ length).
  - 4× directional flat patch/sector antennas oriented at $90^\circ$ quadrants with $45^\circ$ elevation tilt.
* **Propulsion**:
  - 6× brushless pancake motors driving 2-blade carbon folding propellers ($0.21\,\text{m}$ radius).

---

### 2.4 Logistics (`DroneType.Logistics`)
* **Role**: High-payload autonomous cargo delivery to frontline strongpoints.
* **Airframe Geometry**:
  - Heavy-lift quadcopter with thick-walled carbon tube arms ($arm = 0.82\,\text{m}$, total span $2.30\,\text{m}$).
  - Reinforced chassis designed to carry underslung external cargo containers.
  - Wide-stance carbon landing gear designed for rough unimproved terrain landings.
* **Payload Bay**:
  - Quick-release ventral cargo pod ($0.36\,\text{m}$ width, $0.26\,\text{m}$ height, $0.50\,\text{m}$ length) secured with synthetic high-tensile rubber cargo tie-down straps and steel buckles.
* **Propulsion**:
  - 4× heavy industrial multirotor motors driving $0.33\,\text{m}$ radius heavy-lift propellers.

---

### 2.5 Tactical Bomber (`DroneType.Bomber`)
* **Role**: Loitering precision gravity bomb delivery.
* **Airframe Geometry**:
  - Hexacopter chassis ($arm = 0.78\,\text{m}$, total span $2.16\,\text{m}$).
  - Underslung pneumatic/electro-mechanical bomb release rack.
* **Armament**:
  - 4× finned free-fall fragmentation / high-explosive aerial munitions ($0.056\,\text{m}$ diameter, $0.23\,\text{m}$ length, cruciform stabilizing fins).
* **Sensor**:
  - High-precision downward-facing nadir targeting camera for computed impact point (CCIP) delivery.

---

### 2.6 Interceptor (`DroneType.Interceptor`)
* **Role**: High-speed counter-UAS interceptor.
* **Airframe Geometry**:
  - Aerodynamically enclosed teardrop fuselage minimizing drag at high Mach numbers ($0.60\,\text{m}$ span).
  - Swept carbon arm struts with faired motor mounts.
  - Single vertical dorsal stabilizer fin.
* **Sensor & Guidance**:
  - Transparent aerodynamic nose dome housing an optical target tracker with $+15.0^\circ$ up-tilt for proportional navigation intercept trajectories.

---

### 2.7 Decoy (`DroneType.Decoy`)
* **Role**: Radar cross-section (RCS) spoofing and air defense saturation.
* **Airframe Geometry**:
  - Expanded polypropylene (EPP) foam delta-wing aircraft ($1.50\,\text{m}$ span).
  - Swept leading edges with twin vertical tip fins.
  - Simple pusher motor mounted at trailing edge ($0.14\,\text{m}$ prop radius).
* **Avionics**:
  - Low-cost autopilot, corner radar reflector, and RF signature repeater module.

---

## 3. Visual Representation & Dual Mesh Pipeline

The viewer provides two alternative 3D asset representations switchable via hotkey **`M`**:

```mermaid
graph TD
    A[ReplayViewer Spawn Request] --> B{Blender FBX Assets Available?}
    B -->|Yes + Blender Toggle Active| C[Load FBX from Resources/Models/]
    B -->|No / Procedural Mode| D[Procedural MeshBuilder Synthesis]
    C --> E[Map Submeshes to Material Slots]
    D --> E
    E --> F[Attach DroneRig: Rotors, Discs, Strobes, Colliders]
```

1. **Procedural `MeshBuilder` Synthesis (`DroneModels.cs`)**:
   - Zero external disk asset dependency; compiled directly from C# primitives (`Box`, `Cylinder`, `Sphere`, `Cone`, `Quad`, `Tri`).
   - Dynamic UV coordinates and vertex colors.
   - PBR material assignments via `Mats.cs` using Unity URP Lit shaders.
2. **Blender Low-Poly FBX Pipeline (`Tools/Blender/make_models.py`)**:
   - Scripted headless Blender generation creating `.fbx` meshes for `drone_recon`, `drone_fpv`, `drone_relay`, `drone_heavy`, `drone_wing`, `drone_decoy`, and `station`.
   - Submesh convention: `Body*` meshes receive team/type tint; `Frame*` receive neutral dark PBR paint; `Rotor*` (or `RotorFwd*`) are isolated for runtime spinning animations.
