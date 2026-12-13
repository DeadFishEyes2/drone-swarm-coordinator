# Drone Flight Dynamics & Kinematic Simulation

## 1. Simulation Hierarchy: Core vs. Viewer

The PATR system implements a strict division between **logical communication scheduling** and **spatial flight kinematics**:

```
+-------------------------------------------------------------------------------+
|                       LOGICAL SCHEDULING (Patr.Core)                          |
+-------------------------------------------------------------------------------+
| - Request releases, transmission durations, deadlines, handover penalties.   |
| - Channel competition, preemption, and queue state machine.                   |
| - Pure 1D timeline; no spatial physics or 3D vector computation.              |
+-------------------------------------------------------------------------------+
                                        |
                   Events & Orbits      v
+-------------------------------------------------------------------------------+
|                      SPATIAL KINEMATICS (Patr.Viewer)                         |
+-------------------------------------------------------------------------------+
| - Deterministic continuous trajectory evaluation: Position(t) and Attitude(t).|
| - Aerodynamic banking, nose-down pitch, terminal dive geometry.              |
| - Drag-decelerated ballistic crash trajectories upon communication timeout.   |
+-------------------------------------------------------------------------------+
```

---

## 2. Trajectory Generation Algorithms

At any simulation time $t$, each drone's position is computed analytically by `FlightPosition(DroneView d, double t)` in `ReplayViewer.cs`:

### 2.1 Kamikaze Trajectory
The Kamikaze flight path is divided into three distinct chronological phases:

```
[ Așteptare (Holding) ] --------> [ Transit / Cruise ] --------> [ Terminal Dive ]
  t < StrikeLaunch                 StrikeLaunch <= t < Arr         f in [0.86, 1.0]
  Circular loiter 3m               Linear interpolation            Smooth power curve
  at d.Start (alt = 38-55m)        h(f) = Lerp(Start, End, f)      down to vehicle aim
```

1. **Holding Phase ($t < T_{\text{launch}}$)**:
   The drone loiters above its designated staging area, holding altitude $h_{\text{ground}} + \text{Alt}$ and drifting in a $3.0\,\text{m}$ radius orbit:
   $$\mathbf{p}_{\text{horiz}}(t) = \mathbf{p}_{\text{start}} + 3.0 \begin{pmatrix} \cos(\phi + 0.25 t) \\ \sin(\phi + 0.25 t) \end{pmatrix}$$
   $$y(t) = \text{Ground}(\mathbf{p}_{\text{start}}) + \text{Alt}$$
2. **Transit Cruise Phase ($T_{\text{launch}} \le t < T_{\text{arrival}}$)**:
   Normalized flight progress is defined as:
   $$f = \text{clamp}\left(\frac{t - T_{\text{launch}}}{T_{\text{arrival}} - T_{\text{launch}}}, \, 0, \, 1\right)$$
   The horizontal position is linear interpolation from launch to the target aim point:
   $$\mathbf{p}_{\text{horiz}}(f) = (1 - f)\mathbf{p}_{\text{start}} + f \mathbf{p}_{\text{end}}$$
3. **Terminal Dive Phase ($f \in [0.86, 1.0]$)**:
   Terminal descent blends smoothly from cruise altitude down to the exact 3D coordinates of the target vehicle's roof/turret (`d.Aim`):
   $$\text{dive}(f) = \text{SmoothStep}(0.86, 1.00, f) = 3u^2 - 2u^3, \quad u = \frac{f - 0.86}{0.14}$$
   $$y(f) = (1 - \text{dive}^{1.25}) \cdot \left(\text{Ground}(\mathbf{p}) + \text{Alt}\right) + \text{dive}^{1.25} \cdot \mathbf{y}_{\text{aim}}$$

---

### 2.2 Reconnaissance Orbit Kinematics
Recon drones execute precision orbits defined in `Recon.cs`:

```csharp
public sealed class ReconOrbit
{
    public double Radius;        // 300 to 420 m (radius = 300 + 60 * (j % 3))
    public double Height;        // 260 to 340 m (height = 260 + 40 * (j % 3))
    public double SpeedMps;      // Constant cruise speed = 18.0 m/s (~65 km/h)
    public double Phase;         // Initial phase angle in radians
    public double CenterOffsetZ; // Center offset (-60 m relative to strongpoint)
    public double OnStation;     // Time in seconds to reach loiter orbit
}
```

* **Transit Phase ($t < \text{OnStation}$)**:
  Direct straight-line climb from launch near the GCS mast $(0, y_{\text{gcs}}, -700)$ to orbit entry point $(\cos(\text{Phase})R, \text{Height}, \text{CenterOffsetZ} + \sin(\text{Phase})R)$:
  $$f_{\text{transit}} = \frac{t}{\text{OnStation}}, \quad y(t) = 30 + (\text{Height} - 30) \cdot \min(1.0, 1.5 f_{\text{transit}})$$
* **On-Station Loiter Orbit ($t \ge \text{OnStation}$)**:
  Uniform circular orbit centered over the enemy strongpoint with angular velocity $\omega = \frac{v}{R}$:
  $$\alpha(t) = \text{Phase} + \frac{\text{SpeedMps}}{\text{Radius}} \cdot (t - \text{OnStation})$$
  $$\begin{pmatrix} x(t) \\ y(t) \\ z(t) \end{pmatrix} = \begin{pmatrix} R \cos\alpha(t) \\ \text{Height} \\ \text{CenterOffsetZ} + R \sin\alpha(t) \end{pmatrix}$$

---

### 2.3 Relay and Logistics Trajectories
* **Relay Drone**: Multirotor hovering at $95$–$130\,\text{m}$ AGL executing station-keeping with slow elliptical drift ($4.0\,\text{m}$ amplitude) and sinusoidal altitude hunting ($\pm 1.2\,\text{m}$) to simulate wind buffer and GPS hold:
  $$y(t) = \text{Ground}(\mathbf{p}) + \text{Alt} + 1.2 \sin(0.4 t + \phi)$$
* **Logistics Drone**: Periodic back-and-forth shuttle missions between GCS depot and forward tactical supply points:
  $$f(t) = \frac{1}{2} - \frac{1}{2}\cos(0.05 t + \phi), \quad \mathbf{p}(t) = (1 - f(t))\mathbf{p}_{\text{start}} + f(t)\mathbf{p}_{\text{end}}$$

---

## 3. Flight Attitude & Aerodynamic Orientation

The drone's 3D attitude quaternion $\mathbf{q}(t)$ is dynamically computed from its instantaneous velocity and acceleration vectors using central differences:
$$\mathbf{v}(t) = \frac{\mathbf{p}(t + h) - \mathbf{p}(t - h)}{2h}, \quad h = 0.25\,\text{s}$$

```mermaid
flowchart TD
    Pos["FlightPosition p(t-h), p(t), p(t+h)"] --> Vel["Compute Velocity Vector v(t)"]
    Vel --> Heading["Yaw ψ = atan2(vx, vz)"]
    Vel --> TurnRate["Turn Rate dψ/dt from va, vb"]
    TurnRate --> Bank["Bank Angle φ = atan(vh * dψ/dt / g)"]
    Vel --> Descent["Flight Path Angle γ = atan2(-vy, vh)"]
    Descent --> PitchFixed["Fixed-Wing Pitch θ = γ"]
    Descent --> PitchMulti["Multirotor Pitch θ = clamp(1.6 * vh, 0, 32°) + 0.85 * max(0, γ)"]
    Bank --> Rot["Quaternion.Euler(Pitch, Yaw, -Bank)"]
    Heading --> Rot
```

### Aerodynamic Equations:
1. **Yaw (Heading $\psi$)**:
   $$\psi = \text{atan2}(v_x, v_z) \cdot \frac{180^\circ}{\pi}$$
2. **Coordinated Turn Banking ($\phi$)**:
   From centrifugal force equilibrium, lateral banking balances turn rate $\dot{\psi}$:
   $$\tan\phi = \frac{v_h \cdot \dot{\psi}}{g} \implies \phi = \text{clamp}\left(\arctan\left(\frac{v_h \cdot \dot{\psi}}{9.81}\right) \cdot \frac{180^\circ}{\pi}, \, -45^\circ, \, 45^\circ\right)$$
3. **Flight Path Angle ($\gamma$)**:
   $$\gamma = \arctan\left(\frac{-v_y}{\max(0.1, v_h)}\right) \cdot \frac{180^\circ}{\pi} \quad (\gamma > 0 \text{ in descent})$$
4. **Pitch Angle ($\theta$)**:
   - **Fixed-Wing (Recon / Decoy)**: Fuselage aligns with velocity vector ($\theta = \gamma$).
   - **Multirotor (Kamikaze / Relay / Logistics / Bomber / Interceptor)**: Multirotors tilt nose-down to produce forward thrust component:
     $$\theta = \text{clamp}(1.6 \cdot v_h, \, 0^\circ, \, 32^\circ) + 0.85 \cdot \max(0, \gamma)$$
     During terminal dive, multirotors tilt up to $55^\circ$–$70^\circ$ nose-down.

---

## 4. Communication Failure & Crash Ballistics

When a drone misses a mission-critical deadline (`LosesDroneOnMiss = true`), it loses link connection or aborts and transitions to `FallPosition`:

### 4.1 Drag-Decelerated Projectile Motion
Let $\tau = t - t_{\text{lost}} \ge 0$ be the elapsed time since link loss:
$$\mathbf{v}_{\text{lost}} = \frac{\mathbf{p}(t_{\text{lost}} + 0.1) - \mathbf{p}(t_{\text{lost}} - 0.1)}{0.2}$$
$$\mathbf{p}_{\text{fall}}(\tau) = \mathbf{p}_{\text{lost}} + \mathbf{v}_{\text{lost}} e^{-0.3 \tau} \tau + \frac{1}{2} \mathbf{g} \tau^2 \cdot 0.85$$
* **Atmospheric Drag Term ($e^{-0.3 \tau}$)**: Exponentially decays initial forward horizontal velocity.
* **Effective Gravity ($0.85 \mathbf{g}$)**: Accounts for multirotor frame drag and residual blade windmilling ($a_y = -8.34\,\text{m/s}^2$).

### 4.2 Impact Detection & Secondary Effects
- Trajectory integration steps forward at $\Delta \tau = 0.02\,\text{s}$ until $y \le \text{Ground}(x, z) + 0.15\,\text{m}$.
- **Tumble Dynamics**: During freefall, the drone tumbles uncontrolled:
  $$\mathbf{R}(\tau) = \mathbf{R}_{\text{lost}} \cdot \text{Euler}(70^\circ \tau, \, 160^\circ \tau, \, 110^\circ \tau)$$
- **Effects Triggering**:
  - Smoke trail particle emitter attached to drone root activates on link loss.
  - On ground impact ($t_{\text{crash}}$), an explosion event (`Fx.Explosion`) is added to the scene. Kamikaze drones produce heavy $0.6\,\text{m}$ blast radii with secondary shockwaves; reconnaissance drones produce $0.25\,\text{m}$ debris showers.

---

## 5. Visual Scaling & Rotor Motion-Blur

1. **Distance-Adaptive Scale (`autoScale`)**:
   In wide overview cameras, realistic $0.68\,\text{m}$ drones become sub-pixel dots. The viewer implements dynamic visual scaling:
   $$s = \text{clamp}\left(\frac{0.012 \cdot d_{\text{cam}}}{\text{Span}}, \, 1.0, \, 40.0\right)$$
   When the user presses **`V`**, `autoScale` toggles off and all drones render at exact $1:1$ physical scale ($s = 1.0$).
2. **Propeller Motion-Blur Discs**:
   - At high RPM (in flight), detailed 3D blade meshes are hidden, and a translucent circular disc (`mDisc`, $\alpha = 0.22$) is rendered.
   - When paused, or after crashing, the discs are hidden and static 3D blades are rendered at their exact stopped orientations.
