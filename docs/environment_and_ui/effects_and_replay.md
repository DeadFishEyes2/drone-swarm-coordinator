# Replay Mechanics, Effects & Particle Synchronization

## 1. Time Synchronization & Scrubbing (`ReplayViewer.cs`)

Unlike standard game engines where time advances monotonically ($\Delta t > 0$), a mission replay viewer requires **arbitrary temporal scrubbing**: the user can drag the timeline backward or forward, jump directly to critical events, pause, or cycle playback speeds ($0.5\times$ to $16.0\times$).

### Timestamp Invariant:
All visual states (drone positions, attitudes, rotor disc visibility, radio beams, explosions, fire, smoke, and burnt vehicle shaders) are strict **pure mathematical functions of the replay clock** $t_{\text{replay}}$:

```csharp
// ReplayViewer.cs: Update loop
time += Time.deltaTime * speed;
if (time >= sc.Duration) { time = sc.Duration; paused = true; }

// Detect discrete temporal jumps (scrubbing, restart)
double step = System.Math.Abs(time - lastTime);
bool jump = lastTime < 0 || (paused ? step > 0.05 : step > 1.0 + Time.deltaTime * speed);
lastTime = time;
```

---

## 2. Dynamic Particle & Explosion State Machine (`Fx.cs`)

Standard Unity `ParticleSystem` components are stateful and accumulate particles sequentially. If time jumps backward, standard particles linger unnaturally.

`FxEvent` wraps particle emitters in a synchronized lifecycle:

```mermaid
stateDiagram-v2
    [*] --> Unfired: t < TriggerTime (T)
    Unfired --> Active: t >= T (Jump or Normal Playback)
    Active --> Active: Simulate(dt)
    Active --> Unfired: Scrub Backward (t < T) -> Clear & Stop
    Active --> Expired: t > T + 16.0s (Non-lingering explosion died out)
    Active --> BurningWreck: Lingering = true (Steady-state smoke & fire)
```

### Jump Simulation Logic:
When the user scrubs to time $t$:
1. Let $\Delta t = t - T_{\text{trigger}}$.
2. If $\Delta t < 0$, the effect has not happened yet:
   ```csharp
   for (int i = 0; i < Systems.Count; i++)
       Systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
   fired = false;
   if (Flash != null) Flash.enabled = false;
   ```
3. If $\Delta t \ge 0$, the system is fast-forwarded to its exact physical state $\Delta t$ seconds after ignition:
   ```csharp
   float t = (float)System.Math.Min(dt, 14.0); // Steady state after 14s
   for (int i = 0; i < Systems.Count; i++)
   {
       Systems[i].main.simulationSpeed = 1f;
       Systems[i].Simulate(t, true, true, true);
       if (!paused) Systems[i].Play(true);
   }
   ```

---

## 3. Impact & Vehicle Destruction Dynamics

1. **Kamikaze Target Impacts**:
   At $t = T_{\text{arrival}}$, all surviving Kamikaze drones dive into their designated vehicle aim points (`world.AimPoints`), triggering high-yield explosive fireballs with point-light illumination (`Fx.Explosion`).
2. **Secondary Fuel / Ammunition Cook-Off**:
   Direct hits trigger delayed secondary explosions ($+0.6\,\text{s}$ later) representing exploding onboard tank ammunition and diesel fuel tanks.
3. **Vehicle Material Swap to Burnt Charcoal (`World.SetDestroyed`)**:
   When $t \ge T_{\text{hit}} + 0.6\,\text{s}$, the target vehicle's clean green armor material is swapped for a scorched matte charcoal shader (`w.Burnt`, RGB `0.045, 0.040, 0.035`, smoothness $0.08$). Persistent black smoke and licking flames emanate continuously from the turret hatch.
4. **Scrubbing Invariant**:
   If the user scrubs backward past $T_{\text{hit}}$, the destroyed vehicle instantly reverts to its intact, undamaged camouflage finish.
