# Calibrated Statistical Stand-In Detector

## 1. Why a Stand-In Model is Needed

Running the real YOLO deep neural network detector across thousands of Monte Carlo runs presents practical constraints:
1. It requires GPU acceleration and live 3D image rendering in Unity.
2. Headless batch simulations (`Tools/CoreRunner`) need to execute in pure C# in less than a second without graphics hardware or Python dependencies.

To solve this, `Patr.Core.StatisticalDetector` implements a physics-grounded analytic stand-in detector fitted directly to the empirical performance of the real YOLO detector.

---

## 2. Mathematical Formulation (Johnson Criteria Extension)

In optical reconnaissance theory, target detection, recognition, and identification probabilities depend primarily on the **number of sensor resolution pixels resolved across the target's critical dimension** (the *Johnson Criteria*):

### 2.1 Pixels Across Target ($px$)
Given target vehicle length $L_{\text{target}} = 8.0\,\text{m}$, slant range $R_{\text{slant}} = \sqrt{x^2 + y^2 + z^2}$, sensor width $W_{\text{px}} = 640\,\text{px}$, and horizontal field of view $\theta_{\text{HFOV}} = 14.0^\circ$:

$$px = \frac{L_{\text{target}} \cdot W_{\text{px}}}{2 \cdot R_{\text{slant}} \cdot \tan\left(\frac{\theta_{\text{HFOV}}}{2}\right)}$$

### 2.2 Logistic Detection Function
Confidence score $q$ follows a generalized logistic sigmoidal response with respect to $px$:

$$q_{\text{base}} = \frac{Q_{\text{max}}}{1 + \exp\left(\frac{P_{50} - px}{P_{\text{scale}}}\right)}$$

```
Detection Confidence q
 1.0 |                                              . - - - - - Qmax (0.87)
 0.8 |                                      . - '
 0.6 |                              . - '
 0.4 |                      . - '   P50 = 9.0 px (q = Qmax / 2)
 0.2 |              . - '
 0.0 +---------------------------------------------------------------------
     0px           5px          10px          15px          20px          30px
```

### 2.3 Environmental & Gimbal Jitter Penalties:
1. **Low Look-Down Elevation Penalty**:
   At grazing angles ($\phi_{\text{elev}} < 20^\circ$), earth berms, trenches, and vegetation occlude vehicles:
   $$q = q \times \text{LowElevationFactor} \quad (\text{Factor} = 0.71 \text{ if } \phi_{\text{elev}} < 20.0^\circ)$$
2. **Gimbal Pointing Error ($\epsilon_{\text{pan}}, \epsilon_{\text{tilt}}$)**:
   Gimbal servos suffer from Gaussian pointing error $\sigma = 1.5^\circ$:
   $$\epsilon_{\text{total}} = \sqrt{\epsilon_{\text{pan}}^2 + \epsilon_{\text{tilt}}^2}$$
   - If $\epsilon_{\text{total}} > \frac{\theta_{\text{HFOV}}}{2} = 7.0^\circ$: Target is outside sensor frame $\implies q = q \times 0.05$.
   - If $4.2^\circ < \epsilon_{\text{total}} \le 7.0^\circ$: Target is partially clipped by the frame border $\implies q$ degrades linearly down to $30\%$.
3. **Stochastic Atmospheric Noise**:
   A uniform noise term $\pm \text{Noise}$ ($\text{Noise} = 0.060$) models thermal shimmer, atmospheric haze, and transient solar reflections:
   $$q_{\text{final}} = \text{clamp}(q + \mathcal{U}(-\text{Noise}, \text{Noise}), \, 0.0, \, 0.99)$$

---

## 3. Calibration Against Real YOLO Inference (`Tools/CV/calibrate.py`)

The parameters of `StatisticalDetector` were calibrated by running 400 randomized Recon views in Unity, detecting targets with the real YOLO model, and running non-linear least squares regression:

```
Command:
python Tools/CV/calibrate.py --csv Tools/CV/calibration.csv --plot calibration.png --write
```

### Fitted Parameter Values:
- **$Q_{\text{max}} = 0.870$**: Maximum single-look detection confidence plateaus at $87\%$ (due to camouflage).
- **$P_{50} = 9.0\,\text{px}$**: Half-confidence threshold reached when the vehicle spans 9 pixels.
- **$P_{\text{scale}} = 1.0\,\text{px}$**: Steepness of the detection transition.
- **$\text{LowElevationFactor} = 0.71$**: $29\%$ confidence drop below $20^\circ$ elevation.
- **$\text{Noise} = \pm 0.060$**: Residual look-to-look noise standard deviation.
- **RMS Regression Error**: **$0.042$** (reflecting an exceptionally close fit between the statistical stand-in and real deep learning inference).
