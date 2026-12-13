# Drone Avionics, Radio Links & Sensor Payloads

## 1. RF Link Architecture & Communication Protocols

In the PATR multi-drone operational theater, communication between the Ground Control Station (GCS) and airborne swarms relies on digital RF datalinks operating across shared channel bands:

```mermaid
graph TD
    subgraph GCS ["Ground Control Station (GCS / Server)"]
        Mast["30m Guyed Tower"]
        Transceiver["Multi-Channel RF Transceiver (M=2..8)"]
        Mast --- Transceiver
    end

    subgraph AirborneSwarm ["Contested Airspace"]
        D_Recon["Recon Drones (IDs 10-15)<br/>High-Bandwidth EO/IR Downlink"]
        D_Relay["Relay Hexacopter (IDs 50, 52..)<br/>Crossband Mesh & Repeaters"]
        D_Logistics["Logistics Quad (IDs 51, 53..)<br/>Periodic Telemetry Burst"]
        D_Kamikaze["Kamikaze Strike Swarm (IDs 100-107)<br/>Low-Latency Command Uplink & Telemetry"]
    end

    Transceiver <===>|"Channel 0 (Cyan)"| D_Recon
    Transceiver <===>|"Channel 1 (Yellow)"| D_Kamikaze
    Transceiver <===>|"Channel 2 (Green)"| D_Relay
    Transceiver <===>|"Channel 3 (Pink)"| D_Logistics
```

---

## 2. RF Transceiver Specifications by Drone Class

| Drone Class | Uplink / Downlink Band | Antenna Hardware | Typical Throughput | Packet / Message Type | Transmit Power ($P_{\text{tx}}$) |
|---|---|---|---|---|---|
| **Kamikaze** | $2.4\,\text{GHz}$ FHSS Command Uplink | Circular polarized cloverleaf / lollipop antenna | $128\text{ kbps}$ command, $2\text{ Mbps}$ video burst | Target update coordinates, Arm/Abort commands | $1.0\text{ W}$ ($30\text{ dBm}$) |
| **Recon** | $5.8\,\text{GHz}$ Digital Video Downlink | Dual steerable blade antennas | $15\text{--}25\text{ Mbps}$ | High-resolution JPEG image sets, gimbal telemetry | $2.5\text{ W}$ ($34\text{ dBm}$) |
| **Relay** | Dual-band $2.4\,\text{GHz} / 5.8\,\text{GHz}$ | $0.4\text{ m}$ central omni dipole + 4 sector patch arrays | $50\text{ Mbps}$ aggregate mesh bridge | Packet retransmission, link amplification | $5.0\text{ W}$ ($37\text{ dBm}$) |
| **Logistics** | $868\text{--}915\,\text{MHz}$ Long-range telemetry | Monopole whip antenna | $19.2\text{ kbps}$ | GPS coordinate beacon, battery state-of-charge | $0.5\text{ W}$ ($27\text{ dBm}$) |

---

## 3. Optical Sensor & EO/IR Gimbal Specifications

Reconnaissance and targeting rely on optical sensor payloads calibrated for target detection at ranges up to $2.0\,\text{km}$:

### 3.1 Reconnaissance Gimbal (`ReconCamera`)
* **Horizontal Field of View (HFOV)**: $\theta_{\text{hfov}} = 14.0^\circ$ (narrow telephoto zoom).
* **Sensor Resolution**: $640 \times 640\,\text{px}$ square framing ($1:1$ aspect ratio).
* **Optical Format**: 1/2.3" optical sensor equivalent with motorized auto-iris.
* **Angular Resolution (IFOV)**:
  $$\text{IFOV} = \frac{\theta_{\text{hfov}}}{W_{\text{px}}} = \frac{14.0^\circ \times \frac{\pi}{180}}{640} = 0.3818\,\text{mrad/pixel}$$
* **Ground Sample Distance (GSD)**:
  At a typical loiter slant range $R_{\text{slant}} = 450\,\text{m}$:
  $$\text{GSD} = R_{\text{slant}} \cdot \text{IFOV} = 450 \times 0.0003818 \approx 0.172\,\text{m/pixel} \quad (17.2\,\text{cm/px})$$
  An $8.0\,\text{m}$ T-72 battle tank subtends:
  $$px = \frac{8.0\,\text{m}}{0.172\,\text{m/pixel}} \approx 46.5\text{ pixels}$$
  *According to the Johnson criteria, $46$ pixels across the vehicle provides more than enough structural detail for confident automated identification ($q > 0.85$).*

### 3.2 Gimbal Pointing Jitter Model
Gimbal servo drift, structural vibration from the pusher engine, and atmospheric turbulence introduce 2-axis pointing jitter:
$$\epsilon_{\text{pan}} \sim \mathcal{N}(0, \, \sigma_{\text{pointing}}^2), \quad \epsilon_{\text{tilt}} \sim \mathcal{N}(0, \, \sigma_{\text{pointing}}^2), \quad \sigma_{\text{pointing}} = 1.5^\circ$$
- If the total angular deflection $\sqrt{\epsilon_{\text{pan}}^2 + \epsilon_{\text{tilt}}^2} > 7.0^\circ$, the target falls completely outside the $14^\circ$ sensor frame, resulting in detection dropouts.

---

## 4. Signal-to-Interference-plus-Noise Ratio (SINR) Under Jamming

When the enemy activates electronic jamming, channel degradation follows Friis transmission and interference models:

$$\text{SINR} = \frac{P_{\text{tx}} G_{\text{tx}} G_{\text{rx}} \left(\frac{\lambda}{4\pi R}\right)^2}{N_0 B + P_{\text{jam}} G_{\text{jam}} G_{\text{rx}} \left(\frac{\lambda}{4\pi R_{\text{jam}}}\right)^2}$$

- **Normal Regime**: With no jammer ($P_{\text{jam}} = 0$), $\text{SINR} > 22\,\text{dB}$, supporting full modulation rates without packet loss.
- **Jamming Regime ($t \in [85, 115]\,\text{s}$)**: Barrage electronic noise forces $\text{SINR} < 3\,\text{dB}$ across targeted channels, tripping the bit error rate threshold and forcing the simulator's preemption logic to mark the channel as lost (`JamChannelsLost = 1`).
