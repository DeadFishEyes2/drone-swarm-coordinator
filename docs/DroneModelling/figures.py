"""
Figures for the drone-modelling textbook. Every plot is computed from the models described in the text,
using the reference drones of the worked examples (Q10 quad, R-10 fixed wing), so the numbers agree.
Run:  python figures.py      (writes figs/*.svg and prints the key numbers used in the text)
"""
import math
import os

import numpy as np
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from matplotlib.patches import FancyArrowPatch, FancyBboxPatch, Circle, Polygon, Arc, Rectangle, Ellipse  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "figs")
os.makedirs(OUT, exist_ok=True)

plt.rcParams.update({
    "font.family": "DejaVu Sans", "font.size": 8.6, "mathtext.fontset": "stix",
    "axes.spines.top": False, "axes.spines.right": False, "axes.grid": True, "grid.color": "#e3e7ec",
    "grid.linewidth": 0.6, "axes.edgecolor": "#555", "axes.labelcolor": "#222", "xtick.color": "#444",
    "ytick.color": "#444", "legend.frameon": False, "savefig.bbox": "tight", "savefig.pad_inches": 0.04,
    "lines.linewidth": 1.6, "svg.fonttype": "path",
})
C = ["#1f4e79", "#c0504d", "#2e7d32", "#8a5a00", "#5b3f8c", "#2b8a9e", "#777777"]
ACC = C[0]
NUM = {}


def save(fig, name):
    fig.savefig(os.path.join(OUT, name + ".svg"))
    plt.close(fig)


def arrow(ax, p0, p1, color="#222", lw=1.3, style="-|>", ms=9, **kw):
    ax.add_patch(FancyArrowPatch(p0, p1, arrowstyle=style, mutation_scale=ms, color=color, lw=lw,
                                 shrinkA=0, shrinkB=0, **kw))


def blk(ax, xy, w, h, text, fc="#e9eff5", ec=ACC, fs=8.4, bold=False, tc="#1a1a1a"):
    x, y = xy
    ax.add_patch(FancyBboxPatch((x - w / 2, y - h / 2), w, h, boxstyle="round,pad=0.012,rounding_size=0.03",
                                fc=fc, ec=ec, lw=1.1))
    ax.text(x, y, text, ha="center", va="center", fontsize=fs, color=tc, weight="bold" if bold else "normal")


def blank(w, h):
    fig, ax = plt.subplots(figsize=(w, h))
    ax.set_axis_off()
    ax.set_aspect("equal")
    return fig, ax


# ===================================================================== physical models (shared with the text)
G = 9.81
RHO0 = 1.225


def isa(h):
    T = 288.15 - 0.0065 * h
    p = 101325.0 * (T / 288.15) ** 5.2559
    return T, p, p / (287.05 * T)


class Prop:
    def __init__(self, D, CT, CP):
        self.D, self.CT, self.CP = D, CT, CP
        self.A = math.pi * D * D / 4

    def kT(self, rho=RHO0):
        return self.CT * rho * self.D ** 4 / (2 * math.pi) ** 2

    def kQ(self, rho=RHO0):
        return self.CP * rho * self.D ** 5 / (2 * math.pi) ** 3


class Motor:
    def __init__(self, Kv, R, I0, J):
        self.Ke = 60.0 / (2 * math.pi * Kv)
        self.Kt = self.Ke
        self.R, self.I0, self.J = R, I0, J


# Q10 reference quad: 2.4 kg, 4 x 10x4.5 props, 4S LiPo
Q10 = dict(m=2.4, N=4, prop=Prop(0.254, 0.11, 0.045), motor=Motor(920, 0.12, 0.5, 3.0e-5), Vbat=14.8,
           Ebat=74.0, usable=0.85, eta_esc=0.95, CDA=0.025, arm=0.215, Jb=(0.025, 0.025, 0.045))


def hover_point(d, rho=RHO0):
    p, mo = d["prop"], d["motor"]
    T = d["m"] * G / d["N"]
    w = math.sqrt(T / p.kT(rho))
    Q = p.kQ(rho) * w * w
    I = Q / mo.Kt + mo.I0
    V = I * mo.R + mo.Ke * w
    Psh = Q * w
    Pel = V * I
    vh = math.sqrt(T / (2 * rho * p.A))
    return dict(T=T, w=w, rpm=w * 60 / (2 * math.pi), Q=Q, I=I, V=V, Psh=Psh, Pel=Pel, vh=vh, Pid=T * vh,
                FM=T * vh / Psh, eta_m=Psh / Pel, thr=V / d["Vbat"])


def steady_w(d, V, rho=RHO0):
    p, mo = d["prop"], d["motor"]
    a = p.kQ(rho)
    b = mo.Kt * mo.Ke / mo.R
    c = -(mo.Kt * V / mo.R - mo.Kt * mo.I0)
    return (-b + math.sqrt(b * b - 4 * a * c)) / (2 * a)


hp = hover_point(Q10)
wmax = steady_w(Q10, Q10["Vbat"])
Tmax = Q10["prop"].kT() * wmax ** 2
Pbat_hover = hp["Pel"] * 4 / Q10["eta_esc"]
NUM.update({"hover_T": hp["T"], "hover_rpm": hp["rpm"], "hover_w": hp["w"], "hover_Psh": hp["Psh"], "hover_Q": hp["Q"],
            "hover_I": hp["I"], "hover_V": hp["V"], "hover_Pel": hp["Pel"], "vh": hp["vh"], "Pid": hp["Pid"],
            "FM": hp["FM"], "eta_m": hp["eta_m"], "throttle": hp["thr"], "kT": Q10["prop"].kT(), "kQ": Q10["prop"].kQ(),
            "wmax": wmax, "rpm_max": wmax * 60 / 2 / math.pi, "Tmax_rotor": Tmax, "TW": 4 * Tmax / (Q10["m"] * G),
            "Pbat_hover": Pbat_hover, "t_hover_min": Q10["Ebat"] * Q10["usable"] / Pbat_hover * 60,
            "Ibat_hover": Pbat_hover / Q10["Vbat"], "Imax_motor": (Q10["Vbat"] - Q10["motor"].Ke * wmax) / Q10["motor"].R})
mo = Q10["motor"]
tau_m = mo.J / (mo.Kt * mo.Ke / mo.R + 2 * Q10["prop"].kQ() * hp["w"])
NUM["tau_m"] = tau_m


def induced_ff(T, rho, A, Vxy, Vz):
    """Glauert induced velocity (fixed point / Newton). Vz: axial inflow (+ = air going down through the disc)."""
    vh2 = T / (2 * rho * A)
    vi = math.sqrt(vh2)
    for _ in range(60):
        f = vi - vh2 / math.sqrt(Vxy ** 2 + (Vz + vi) ** 2)
        df = 1 + vh2 * (Vz + vi) / (Vxy ** 2 + (Vz + vi) ** 2) ** 1.5
        vi = max(1e-6, vi - f / df)
    return vi


def quad_power(V, d=Q10, rho=RHO0, payload=0.0, wind=0.0, kappa=1.15):
    """Level forward flight at airspeed V. Returns dict of power components (shaft, all rotors)."""
    p = d["prop"]
    m = d["m"] + payload
    W = m * G
    Dp = 0.5 * rho * d["CDA"] * V * V
    th = math.atan2(Dp, W)
    T = math.hypot(W, Dp) / d["N"]
    Vxy, Vz = V * math.cos(th), V * math.sin(th)
    vi = induced_ff(T, rho, p.A, Vxy, Vz)
    Pi = kappa * T * vi * d["N"]
    h0 = hover_point(d, rho)
    P0h = (h0["Psh"] - kappa * h0["Pid"]) * d["N"]
    tipspeed = h0["w"] * p.D / 2
    mu = Vxy / tipspeed
    P0 = P0h * (1 + 4.65 * mu * mu)
    Ppar = Dp * V
    return dict(Pi=Pi, P0=P0, Ppar=Ppar, P=Pi + P0 + Ppar, tilt=math.degrees(th))


# R-10 reference fixed wing: 10 kg, 2.7 m span, 0.55 m^2
R10 = dict(m=10.0, S=0.55, b=2.7, CD0=0.04, e=0.8, CLmax=1.3, eta_p=0.65, eta_m=0.85, E=600.0)
R10["AR"] = R10["b"] ** 2 / R10["S"]
R10["K"] = 1 / (math.pi * R10["e"] * R10["AR"])


def fw_power(V, d=R10, rho=RHO0):
    W = d["m"] * G
    q = 0.5 * rho * V * V
    CL = W / (q * d["S"])
    CD = d["CD0"] + d["K"] * CL * CL
    return q * d["S"] * CD * V, CL, q * d["S"] * CD


W10 = R10["m"] * G
Vs = math.sqrt(2 * W10 / (RHO0 * R10["S"] * R10["CLmax"]))
Vmd = math.sqrt(2 * W10 / (RHO0 * R10["S"] * math.sqrt(R10["CD0"] / R10["K"])))
Vmp = math.sqrt(2 * W10 / (RHO0 * R10["S"] * math.sqrt(3 * R10["CD0"] / R10["K"])))
P22, CL22, D22 = fw_power(22.0)
NUM.update({"R10_AR": R10["AR"], "R10_K": R10["K"], "Vs": Vs, "Vmd": Vmd, "Vmp": Vmp,
            "LDmax": 1 / (2 * math.sqrt(R10["K"] * R10["CD0"])), "P22_aero": P22, "D22": D22, "CL22": CL22,
            "P22_el": P22 / (R10["eta_p"] * R10["eta_m"]), "R10_endur_h": R10["E"] * 0.85 / (P22 / (R10["eta_p"] * R10["eta_m"]))})


# rain
def mp_lambda(R):
    return 4.1 * R ** -0.21          # mm^-1


def vt(D):
    return np.maximum(0.0, 9.65 - 10.3 * np.exp(-0.6 * D))


def rain_extinction(R):
    lam = mp_lambda(R)
    return math.pi * 8000.0 / lam ** 3 * 1e-6      # m^-1  (Q_ext = 2)


def rain_rate_check(R):
    D = np.linspace(0.05, 8, 4000)
    N = 8000 * np.exp(-mp_lambda(R) * D)
    return 6 * math.pi * 1e-4 * np.trapz(D ** 3 * vt(D) * N, D)


def water_content(R):
    D = np.linspace(0.05, 8, 4000)
    N = 8000 * np.exp(-mp_lambda(R) * D)
    return math.pi / 6 * 1e-9 * 1000 * np.trapz(D ** 3 * N, D)    # kg/m^3


ITU = {1: (0.0000259, 0.9691), 2: (0.0000847, 1.0664), 4: (0.0001071, 1.6009), 6: (0.0007056, 1.5900),
       8: (0.004115, 1.3905), 10: (0.01217, 1.2571), 12: (0.02386, 1.1825), 20: (0.09164, 1.0568), 30: (0.2403, 0.9485)}


def itu_k_alpha(f):
    fs = sorted(ITU)
    for a, b in zip(fs, fs[1:]):
        if a <= f <= b:
            t = (math.log10(f) - math.log10(a)) / (math.log10(b) - math.log10(a))
            k = 10 ** (math.log10(ITU[a][0]) + t * (math.log10(ITU[b][0]) - math.log10(ITU[a][0])))
            al = ITU[a][1] + t * (ITU[b][1] - ITU[a][1])
            return k, al
    raise ValueError(f)


def gamma_rain(f, R):
    k, a = itu_k_alpha(f)
    return k * R ** a


for R in (10, 50):
    NUM["vis_km_%d" % R] = 3.912 / rain_extinction(R) / 1000
    NUM["Rcheck_%d" % R] = rain_rate_check(R)
    NUM["W_%d" % R] = water_content(R)
for f in (2.4, 5.8, 10):
    NUM["gamma_%s_50" % f] = gamma_rain(f, 50)


# ===================================================================== FIGURES
def f_overview():
    fig, ax = blank(7.4, 3.7)
    ax.set_xlim(0, 10); ax.set_ylim(0, 5)
    blk(ax, (1.2, 4.2), 2.0, 0.7, "Mission & scheduler\n(channels, deadlines)", fc="#f5f2fa", ec=C[4])
    blk(ax, (3.7, 4.2), 1.9, 0.7, "Navigation\n(waypoints, RTB)", fc="#f5f2fa", ec=C[4])
    blk(ax, (6.2, 4.2), 2.1, 0.7, "Flight controller\n(position→rate)", fc="#f5f2fa", ec=C[4])
    blk(ax, (8.7, 4.2), 1.5, 0.7, "Mixer\n(allocation)", fc="#f5f2fa", ec=C[4])
    blk(ax, (8.7, 2.7), 1.5, 0.7, "ESC + motors\n(ω dynamics)")
    blk(ax, (6.2, 2.7), 2.1, 0.7, "Rotor aerodynamics\nT, Q, H-force")
    blk(ax, (3.7, 2.7), 1.9, 0.7, "Rigid body 6-DOF\n(Newton–Euler)")
    blk(ax, (1.2, 2.7), 2.0, 0.7, "Sensors / state\nestimate")
    blk(ax, (8.7, 1.1), 1.5, 0.7, "Battery\n(SoC, sag)")
    blk(ax, (5.15, 0.8), 3.9, 0.75, "Environment\nair density ρ(h) · wind + gusts · rain R(t)", fc="#eef7ee", ec=C[2], fs=7.8)
    blk(ax, (1.2, 1.1), 2.0, 0.7, "Radio link\n(path + rain loss)", fc="#eef7ee", ec=C[2])
    for a, b in [((2.2, 4.2), (2.75, 4.2)), ((4.65, 4.2), (5.15, 4.2)), ((7.25, 4.2), (7.95, 4.2)),
                 ((8.7, 3.85), (8.7, 3.05)), ((7.95, 2.7), (7.25, 2.7)), ((5.15, 2.7), (4.65, 2.7)),
                 ((2.75, 2.7), (2.2, 2.7)), ((8.7, 1.45), (8.7, 2.35))]:
        arrow(ax, a, b)
    arrow(ax, (1.2, 3.05), (1.2, 3.85))
    arrow(ax, (1.2, 3.05), (6.0, 3.85), color="#888", lw=0.9)
    arrow(ax, (5.0, 1.18), (6.0, 2.35), color=C[2]); arrow(ax, (4.2, 1.18), (3.7, 2.35), color=C[2])
    arrow(ax, (3.2, 0.85), (2.2, 1.0), color=C[2])
    arrow(ax, (1.2, 1.45), (1.2, 2.3), color=C[2], style="-|>")
    ax.text(0.15, 1.85, "link quality\n→ channels", fontsize=7.2, color=C[2])
    ax.text(5.0, 3.35, "forces &\nmoments", fontsize=7.2, ha="center", color="#555")
    save(fig, "f_overview")


def f_fidelity():
    fig, ax = plt.subplots(figsize=(6.4, 2.6))
    levels = ["L0 kinematic", "L1 point-mass\ndynamic", "L2 6-DOF\nrigid body", "L3 autopilot\nSITL"]
    cost = [0.02, 0.5, 60, 2000]
    real = [1, 2.2, 3.6, 4.2]
    ax.barh(range(4), cost, color=[C[6], C[0], C[1], C[4]], height=0.55)
    ax.set_xscale("log"); ax.set_yticks(range(4)); ax.set_yticklabels(levels)
    ax.set_xlabel("relative CPU cost per drone-second (log scale)")
    for i, t in enumerate(["batch sweeps, thousands of runs", "default batch: thrust, drag, wind, battery",
                           "live 3D, blades, validation", "showcase / certification-style checks"]):
        ax.text(cost[i] * 1.4, i, t, va="center", fontsize=7.6)
    ax.set_xlim(0.01, 3e5); ax.invert_yaxis(); ax.grid(axis="y", visible=False)
    save(fig, "f_fidelity")


def naca(m=0.04, p=0.4, t=0.12, n=120):
    x = (1 - np.cos(np.linspace(0, math.pi, n))) / 2
    yt = 5 * t * (0.2969 * np.sqrt(x) - 0.126 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4)
    yc = np.where(x < p, m / p ** 2 * (2 * p * x - x ** 2), m / (1 - p) ** 2 * ((1 - 2 * p) + 2 * p * x - x ** 2))
    dyc = np.where(x < p, 2 * m / p ** 2 * (p - x), 2 * m / (1 - p) ** 2 * (p - x))
    th = np.arctan(dyc)
    xu, yu = x - yt * np.sin(th), yc + yt * np.cos(th)
    xl, yl = x + yt * np.sin(th), yc - yt * np.cos(th)
    return np.concatenate([xu[::-1], xl[1:]]), np.concatenate([yu[::-1], yl[1:]])


def f_airfoil():
    fig, ax = blank(6.0, 2.7)
    a = math.radians(8)
    x, y = naca()
    xr = (x - 0.25) * math.cos(-a) - y * math.sin(-a)
    yr = (x - 0.25) * math.sin(-a) + y * math.cos(-a)
    ax.fill(xr, yr, fc="#dfe7f0", ec=ACC, lw=1.2)
    ax.plot([-0.25 * math.cos(a) - 0.0, 0.75 * math.cos(a)], [0.25 * math.sin(a), -0.75 * math.sin(a)], "--", color="#777", lw=0.8)
    ax.text(0.78, -0.13, "chord line", fontsize=7.5, color="#555")
    arrow(ax, (-1.05, 0), (-0.45, 0), color=C[2], lw=1.5)
    ax.text(-1.05, 0.05, r"relative wind $V_\infty$", fontsize=8.5, color=C[2])
    ax.plot([-0.4, 1.0], [0, 0], ":", color=C[2], lw=0.8)
    ax.add_patch(Arc((0, 0), 1.2, 1.2, theta1=-8, theta2=0, color="#333", lw=0.9))
    ax.text(0.62, -0.06, r"$\alpha$", fontsize=10)
    arrow(ax, (0.0, 0.02), (0.0, 0.62), color=C[1], lw=1.8)
    ax.text(0.03, 0.55, r"lift $L \perp V_\infty$", fontsize=8.5, color=C[1])
    arrow(ax, (0.0, 0.02), (0.38, 0.02), color=C[3], lw=1.8)
    ax.text(0.2, 0.06, r"drag $D$", fontsize=8.5, color=C[3])
    ax.plot(0, 0, "o", color="#222", ms=3)
    ax.text(-0.12, -0.12, "quarter chord", fontsize=7, color="#555")
    ax.set_xlim(-1.1, 1.2); ax.set_ylim(-0.3, 0.75)
    save(fig, "f_airfoil")


def f_clalpha():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.6, 2.5))
    al = np.linspace(-6, 22, 300)
    a0 = -3.5
    cl_lin = 2 * math.pi * np.radians(al - a0) * 0.9
    stall = 13.0
    cl = np.where(al < stall, cl_lin, cl_lin[np.searchsorted(al, stall)] * np.exp(-((al - stall) / 7.0) ** 2) * 0.55
                  + 0.45 * cl_lin[np.searchsorted(al, stall)] * np.exp(-(al - stall) / 25))
    clmax_i = np.argmax(cl)
    a1.plot(al, cl_lin, "--", color="#999", lw=1, label=r"thin-airfoil $2\pi\,(\alpha-\alpha_0)$")
    a1.plot(al, cl, color=ACC, label="real section (smoothed)")
    a1.axvline(al[clmax_i], color=C[1], lw=0.8, ls=":")
    a1.text(al[clmax_i] + 0.5, 0.3, "stall", color=C[1], fontsize=8)
    a1.set_xlabel(r"angle of attack $\alpha$ [deg]"); a1.set_ylabel(r"lift coefficient $C_L$")
    a1.legend(fontsize=7, loc="upper left")
    CL = np.linspace(-0.2, 1.4, 200)
    for Re, cd0, k, col in [(5e4, 0.030, 0.035, C[1]), (2e5, 0.014, 0.022, C[0]), (2e6, 0.007, 0.012, C[2])]:
        a2.plot(cd0 + k * (CL - 0.3) ** 2 + 0.002 * CL ** 4, CL, color=col, label="Re = %.0e" % Re)
    a2.set_xlabel(r"drag coefficient $C_D$"); a2.set_ylabel(r"$C_L$"); a2.legend(fontsize=7)
    a2.set_title("drag polar: smaller & slower ⇒ more drag", fontsize=8)
    fig.tight_layout()
    save(fig, "f_clalpha")


def f_streamtube():
    fig, ax = blank(5.0, 3.0)
    y = np.linspace(-3.0, 2.2, 200)
    # stream tube radius: r(z) = R*sqrt(vi/v(z)), v(z) from 0 (far above) to 2vi (far below)
    z = -y
    v = 1 + z / np.sqrt(z * z + 0.6)          # v/vi: 0 far up, 1 at disc, 2 far down
    r = np.sqrt(1 / np.maximum(v, 0.04))
    r = np.minimum(r, 2.4)
    ax.plot(r, y, color=ACC); ax.plot(-r, y, color=ACC)
    ax.fill_betweenx(y, -r, r, color="#e9eff5")
    ax.plot([-1, 1], [0, 0], color="#222", lw=4)
    ax.text(1.15, -0.05, "rotor disc, area A\nthrust T", fontsize=8, va="center")
    for yy, lab in [(1.75, r"$V_0 \approx 0$ far above"), (0.45, r"$v_i$ at the disc"), (-2.6, r"$v_\infty = 2\,v_i$ far wake")]:
        arrow(ax, (0, yy + 0.35), (0, yy - 0.05), color=C[1], lw=1.5)
        ax.text(2.75, yy + 0.12, lab, fontsize=8.2, color=C[1])
    ax.text(-2.4, -2.3, "wake contracts:\n" + r"$A_\infty = A/2$", fontsize=8, color="#444")
    ax.text(-2.4, 1.4, "air drawn in\nfrom all around", fontsize=8, color="#444")
    ax.set_xlim(-2.7, 3.2); ax.set_ylim(-3.1, 2.35)
    save(fig, "f_streamtube")


def f_momentum_climb():
    fig, ax = plt.subplots(figsize=(5.4, 3.0))
    x = np.linspace(0, 3, 200)
    ax.plot(x, -x / 2 + np.sqrt(x * x / 4 + 1), color=ACC, label="climb (momentum theory)")
    xd = np.linspace(-4, -2, 100)
    ax.plot(xd, -xd / 2 - np.sqrt(xd * xd / 4 - 1), color=C[2], label="windmill brake state")
    xv = np.linspace(-2, 0, 100)
    k = [1.0, -1.125, -1.372, -1.718, -0.655]
    ax.plot(xv, sum(c * xv ** i for i, c in enumerate(k)), color=C[1], label="vortex ring state (empirical fit)")
    xb = np.linspace(-2, 0, 50)
    ax.plot(xb, -xb / 2 + np.sqrt(xb * xb / 4 + 1), ":", color="#999", lw=1)
    ax.axvspan(-2, 0, color="#fbecec", zorder=0)
    ax.text(-1.95, 2.25, "VRS: thrust fluctuates,\nsink rate can run away", fontsize=7.3, color=C[1])
    ax.set_xlabel(r"climb speed / hover induced velocity  $V_c / v_h$")
    ax.set_ylabel(r"$v_i / v_h$"); ax.set_ylim(0, 2.6); ax.legend(fontsize=7.2, loc="upper right")
    save(fig, "f_momentum_climb")


def f_bladeelement():
    fig, (a0, ax) = plt.subplots(1, 2, figsize=(6.8, 2.7), gridspec_kw={"width_ratios": [1, 1.55]})
    for a in (a0, ax):
        a.set_axis_off(); a.set_aspect("equal")
    phi, th = math.radians(16), math.radians(26)
    # left: velocity triangle (air velocity seen by the blade section)
    Ut, Up = 2.0, 2.0 * math.tan(phi)
    arrow(a0, (0, Up), (Ut, Up), color="#777", lw=1.2)
    a0.text(Ut / 2, Up + 0.08, r"$\Omega r$ (blade speed, felt as wind)", ha="center", fontsize=7.8, color="#555")
    arrow(a0, (Ut, Up), (Ut, 0), color="#777", lw=1.2)
    a0.text(Ut + 0.06, Up / 2, r"$v_i + V_c$" + "\n(inflow)", fontsize=7.8, color="#555", va="center")
    arrow(a0, (0, Up), (Ut, 0), color=C[2], lw=1.8)
    a0.text(0.45, 0.05, r"$U$", fontsize=11, color=C[2])
    a0.add_patch(Arc((0, Up), 1.3, 1.3, theta1=-math.degrees(phi), theta2=0, color=C[2], lw=1))
    a0.text(0.72, Up - 0.13, r"$\phi$", fontsize=10, color=C[2])
    a0.text(1.0, -0.35, r"$\phi = \arctan\frac{v_i+V_c}{\Omega r}$", fontsize=9, ha="center")
    a0.set_xlim(-0.2, 3.0); a0.set_ylim(-0.6, 0.95)
    # right: blade section with angles and forces; blade moves to the LEFT, air comes from the left-top
    x, y = naca(0.03, 0.4, 0.11)
    xs = (x - 0.25) * 1.6
    ys = y * 1.6
    a = math.pi - th                          # leading edge to the left, nose up by theta
    X = xs * math.cos(a) - (-ys) * math.sin(a)
    Y = xs * math.sin(a) + (-ys) * math.cos(a)
    ax.fill(X, Y, fc="#dfe7f0", ec=ACC, lw=1.2, zorder=2)
    ax.plot([-1.9, 1.9], [0, 0], ":", color="#999", lw=0.8)
    ax.text(1.25, -0.12, "rotor plane", fontsize=7.2, color="#777")
    ax.plot([0, -1.55 * math.cos(th)], [0, 1.55 * math.sin(th)], "--", color=ACC, lw=0.8)
    ax.plot([0, -1.75 * math.cos(phi)], [0, 1.75 * math.sin(phi)], "-", color=C[2], lw=0.9)
    arrow(ax, (-1.75 * math.cos(phi), 1.75 * math.sin(phi)), (-1.05 * math.cos(phi), 1.05 * math.sin(phi)), color=C[2], lw=1.6)
    ax.text(-1.95, 0.55, r"$U$", fontsize=10, color=C[2])
    ax.add_patch(Arc((0, 0), 2.5, 2.5, theta1=180 - math.degrees(phi), theta2=180, color=C[2], lw=1))
    ax.text(-1.42, 0.12, r"$\phi$", fontsize=10, color=C[2])
    ax.add_patch(Arc((0, 0), 1.75, 1.75, theta1=180 - math.degrees(th), theta2=180, color=ACC, lw=1))
    ax.text(-1.02, 0.16, r"$\theta$", fontsize=10, color=ACC)
    ax.text(-1.25, 0.82, r"$\alpha = \theta - \phi$", fontsize=9)
    L = 0.95
    arrow(ax, (0, 0), (L * math.sin(phi), L * math.cos(phi)), color=C[1], lw=1.8)
    ax.text(L * math.sin(phi) + 0.05, L * math.cos(phi) - 0.05, r"$\mathrm{d}L \perp U$", fontsize=9, color=C[1])
    arrow(ax, (0, 0), (0.45 * math.cos(phi), -0.45 * math.sin(phi)), color=C[3], lw=1.8)
    ax.text(0.42, -0.3, r"$\mathrm{d}D \parallel U$", fontsize=9, color=C[3])
    arrow(ax, (1.45, 0.05), (1.45, 0.75), color="#222", lw=1.0)
    ax.text(1.5, 0.62, r"$\mathrm{d}T$", fontsize=9)
    arrow(ax, (1.75, -0.38), (1.15, -0.38), color="#222", lw=1.0)
    ax.text(1.12, -0.55, "blade motion", fontsize=7.2)
    ax.set_xlim(-2.1, 2.1); ax.set_ylim(-0.65, 1.05)
    fig.tight_layout()
    save(fig, "f_bladeelement")


def f_inflow_radial():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.6, 2.4))
    r = np.linspace(0.08, 1, 200)
    sigma, a = 0.10, 5.7
    for (th0, tw, lab, col) in [(math.radians(22), math.radians(-12), "linear twist −12°", ACC),
                                (math.radians(14), 0.0, "untwisted", C[1])]:
        theta = th0 + tw * r
        lam = sigma * a / 16 * (np.sqrt(1 + 32 / (sigma * a) * theta * r) - 1)
        dCT = 0.5 * sigma * a * (theta * r * r - lam * r)
        F = 2 / math.pi * np.arccos(np.exp(-2 * (1 - r) / (2 * lam / 1)))  # Prandtl tip loss (2 blades)
        a1.plot(r, lam, color=col, label=lab)
        a2.plot(r, dCT, color=col, label=lab)
    ri = np.linspace(0.08, 1, 200)
    a1.plot(ri, np.full_like(ri, 0.052), ":", color="#999", lw=1, label="ideal (uniform)")
    a1.set_xlabel(r"radial station $r/R$"); a1.set_ylabel(r"inflow ratio $\lambda = v_i/\Omega R$")
    a2.set_xlabel(r"$r/R$"); a2.set_ylabel(r"thrust loading $\mathrm{d}C_T/\mathrm{d}r$")
    a1.legend(fontsize=7); a2.legend(fontsize=7)
    fig.tight_layout()
    save(fig, "f_inflow_radial")


def f_thrust_rpm():
    fig, a1 = plt.subplots(figsize=(5.4, 2.7))
    p = Q10["prop"]
    rpm = np.linspace(0, 11000, 200)
    w = rpm * 2 * math.pi / 60
    T = p.kT() * w ** 2
    P = p.kQ() * w ** 3
    a1.plot(rpm, T, color=ACC, label="thrust T [N]")
    a1.set_xlabel("rotor speed [rpm]"); a1.set_ylabel("thrust per rotor [N]", color=ACC)
    a2 = a1.twinx()
    a2.plot(rpm, P, color=C[1], label="shaft power [W]")
    a2.set_ylabel("shaft power per rotor [W]", color=C[1]); a2.grid(False)
    a2.spines["right"].set_visible(True)
    a1.axvline(hp["rpm"], ls=":", color="#555", lw=0.9)
    a1.text(hp["rpm"] + 150, 14, "hover\n%.0f rpm" % hp["rpm"], fontsize=7.4)
    a1.axvline(NUM["rpm_max"], ls=":", color="#555", lw=0.9)
    a1.text(NUM["rpm_max"] - 2100, 3, "full throttle\n%.0f rpm" % NUM["rpm_max"], fontsize=7.4)
    save(fig, "f_thrust_rpm")


def f_power_speed():
    fig, ax = plt.subplots(figsize=(5.6, 3.0))
    V = np.linspace(0, 32, 120)
    comps = [quad_power(v) for v in V]
    ax.plot(V, [c["Pi"] for c in comps], color=C[0], label="induced")
    ax.plot(V, [c["P0"] for c in comps], color=C[2], label="profile (blade drag)")
    ax.plot(V, [c["Ppar"] for c in comps], color=C[3], label="parasitic (body drag)")
    tot = np.array([c["P"] for c in comps])
    ax.plot(V, tot, color=C[1], lw=2.2, label="total shaft power")
    i = int(np.argmin(tot)); ax.plot(V[i], tot[i], "o", color=C[1])
    ax.text(V[i] - 1, tot[i] - 45, "min power\n%.0f m/s" % V[i], fontsize=7.3, ha="center")
    # best range: tangent from origin
    j = int(np.argmin(tot[5:] / V[5:])) + 5
    ax.plot([0, V[j] * 1.3], [0, tot[j] * 1.3], ":", color="#666", lw=0.9)
    ax.plot(V[j], tot[j], "s", color="#444", ms=4)
    ax.text(V[j] + 0.6, tot[j] - 25, "max range\n%.0f m/s" % V[j], fontsize=7.3)
    NUM["Vminpow"] = V[i]; NUM["Vmaxrange"] = V[j]; NUM["P_hover_total"] = tot[0]
    ax.set_xlabel("airspeed [m/s]"); ax.set_ylabel("power, Q10 quad [W]"); ax.legend(fontsize=7.2, loc="upper center")
    ax.set_ylim(0, max(tot) * 1.05)
    save(fig, "f_power_speed")


def f_ground_effect():
    fig, ax = plt.subplots(figsize=(4.6, 2.5))
    zr = np.linspace(0.3, 4, 200)
    ax.plot(zr, 1 / (1 - (1 / (4 * zr)) ** 2), color=ACC, label="Cheeseman–Bennett")
    ax.axhline(1, color="#999", lw=0.8)
    ax.set_xlabel(r"height above ground / rotor radius  $z/R$"); ax.set_ylabel(r"$T_{IGE}/T_{OGE}$ at equal power")
    ax.set_ylim(0.95, 1.8); ax.legend(fontsize=7.5)
    save(fig, "f_ground_effect")


def quad_top(ax, cx, cy, s, numbers=True, spin=True, label_axes=True, hexa=False):
    n = 6 if hexa else 4
    if hexa:
        ang = [math.radians(a) for a in (0, 180, -120, 60, 120, -60)]    # PX4 hexa-X order: 1..6
        dirs = [-1, 1, -1, 1, 1, -1]   # placeholder, set below
        cw = [False, True, False, True, False, True]
    else:
        ang = [math.radians(a) for a in (45, -135, -45, 135)]             # angle from +x (forward) toward +y (right)
        cw = [False, False, True, True]                                     # motor 1,2 CCW ; 3,4 CW (PX4 quad-X)
    pos = []
    for a in ang:
        x, y = math.cos(a), math.sin(a)             # x forward, y right (FRD)
        pos.append((cx + y * s, cy + x * s))        # plot: right = +y, up = +x
    for (px, py) in pos:
        ax.plot([cx, px], [cy, py], color="#444", lw=3, solid_capstyle="round")
    ax.add_patch(FancyBboxPatch((cx - 0.17 * s, cy - 0.25 * s), 0.34 * s, 0.5 * s, boxstyle="round,pad=0.02",
                                fc="#cfd8e3", ec="#333", lw=1))
    for i, (px, py) in enumerate(pos):
        ax.add_patch(Circle((px, py), 0.36 * s, fc="#f4f6f9", ec="#888", lw=0.8, ls="--"))
        ax.add_patch(Circle((px, py), 0.06 * s, fc="#333"))
        if spin:
            col = C[1] if cw[i] else C[0]
            if cw[i]:
                ax.add_patch(FancyArrowPatch((px - 0.27 * s, py + 0.05 * s), (px + 0.27 * s, py + 0.05 * s),
                                             connectionstyle="arc3,rad=-0.7", arrowstyle="-|>", mutation_scale=8, color=col, lw=1.1))
            else:
                ax.add_patch(FancyArrowPatch((px + 0.27 * s, py + 0.05 * s), (px - 0.27 * s, py + 0.05 * s),
                                             connectionstyle="arc3,rad=0.7", arrowstyle="-|>", mutation_scale=8, color=col, lw=1.1))
        if numbers:
            ax.text(px, py - 0.2 * s, str(i + 1), ha="center", va="center", fontsize=9, weight="bold")
    if label_axes:
        arrow(ax, (cx, cy), (cx, cy + 0.75 * s), color=C[2], lw=1.5)
        ax.text(cx - 0.12 * s, cy + 0.82 * s, r"$x_b$", fontsize=8.5, color=C[2])
        arrow(ax, (cx, cy), (cx + 0.75 * s, cy), color=C[2], lw=1.5)
        ax.text(cx + 0.62 * s, cy - 0.14 * s, r"$y_b$", fontsize=8.5, color=C[2])
    return pos


def f_quadx():
    fig, ax = blank(6.4, 3.1)
    quad_top(ax, 0, 0, 1.0)
    ax.text(-1.55, -1.25, "blue: CCW (seen from above)   red: CW", fontsize=7.6, color="#444")
    # hexa
    s = 0.9
    cx, cy = 3.3, 0
    ang = [0, 180, -120, 60, 120, -60]       # PX4 hexa-x? we use generic: motor i at angle from forward
    cw = [True, False, True, False, False, True]
    pos = []
    for a in [30, 90, 150, 210, 270, 330]:
        r = math.radians(a)
        pos.append((cx + math.sin(r) * s, cy + math.cos(r) * s))
    for (px, py) in pos:
        ax.plot([cx, px], [cy, py], color="#444", lw=3)
    ax.add_patch(Circle((cx, cy), 0.25 * s, fc="#cfd8e3", ec="#333"))
    for i, (px, py) in enumerate(pos):
        ax.add_patch(Circle((px, py), 0.3 * s, fc="#f4f6f9", ec="#888", lw=0.8, ls="--"))
        col = C[1] if i % 2 == 0 else C[0]
        if i % 2 == 0:
            ax.add_patch(FancyArrowPatch((px - 0.22 * s, py + 0.04), (px + 0.22 * s, py + 0.04), connectionstyle="arc3,rad=-0.7",
                                         arrowstyle="-|>", mutation_scale=7, color=col, lw=1))
        else:
            ax.add_patch(FancyArrowPatch((px + 0.22 * s, py + 0.04), (px - 0.22 * s, py + 0.04), connectionstyle="arc3,rad=0.7",
                                         arrowstyle="-|>", mutation_scale=7, color=col, lw=1))
        ax.text(px, py - 0.17 * s, "%d" % (i + 1), ha="center", va="center", fontsize=8, weight="bold")
    arrow(ax, (cx, cy), (cx, cy + 0.6), color=C[2], lw=1.3)
    ax.text(cx + 0.05, cy + 0.62, r"$x_b$", fontsize=8, color=C[2])
    ax.text(cx - 0.75, -1.25, "hexa-X: rotors at 30° + 60° k,\nalternating spin", fontsize=7.4, color="#444")
    ax.set_xlim(-1.7, 4.5); ax.set_ylim(-1.45, 1.4)
    save(fig, "f_quadx")


def f_frames():
    fig, ax = blank(7.2, 3.0)
    # world NED (left)
    o = np.array([0.3, 1.3])
    ax.text(0.1, 2.55, "world frame W (NED)", fontsize=8.5, weight="bold", color=C[0])
    arrow(ax, o, o + (1.1, 0.5), color=C[0]); ax.text(*(o + (1.12, 0.55)), r"$x_W$ North", fontsize=8, color=C[0])
    arrow(ax, o, o + (1.2, -0.3), color=C[0]); ax.text(*(o + (1.0, -0.55)), r"$y_W$ East", fontsize=8, color=C[0])
    arrow(ax, o, o + (0, -1.0), color=C[0]); ax.text(*(o + (0.06, -1.05)), r"$z_W$ Down", fontsize=8, color=C[0])
    # body (middle)
    b = np.array([4.0, 1.25])
    th = math.radians(-10)

    def rot(v):
        return np.array([v[0] * math.cos(th) - v[1] * math.sin(th), v[0] * math.sin(th) + v[1] * math.cos(th)])
    ax.text(3.0, 2.55, "body frame b (FRD)", fontsize=8.5, weight="bold", color=C[2])
    ax.add_patch(Polygon([b + rot((-0.85, 0.04)), b + rot((0.85, 0.04)), b + rot((0.85, -0.04)), b + rot((-0.85, -0.04))],
                         fc="#999", ec="#333", zorder=2))
    for sx in (-0.8, 0.8):
        ax.add_patch(Ellipse(b + rot((sx, 0.11)), 0.6, 0.07, angle=math.degrees(th), fc="#dfe7f0", ec="#666", zorder=2))
    ax.add_patch(Polygon([b + rot(p) for p in [(-0.2, 0.06), (0.2, 0.06), (0.2, -0.14), (-0.2, -0.14)]],
                         fc="#cfd8e3", ec="#333", zorder=3))
    arrow(ax, b, b + rot((1.3, 0)), color=C[2]); ax.text(*(b + rot((1.33, -0.02))), r"$x_b$ forward", fontsize=8, color=C[2])
    arrow(ax, b, b + rot((0, -1.0)), color=C[2]); ax.text(*(b + rot((0.08, -1.0))), r"$z_b$ down", fontsize=8, color=C[2])
    ax.text(*(b + (-1.25, -0.55)), r"$y_b$ right" + "\n(into page)", fontsize=7.4, color=C[2])
    arrow(ax, b, b + rot((0, 0.95)), color=C[1], lw=1.8)
    ax.text(*(b + rot((0.12, 0.92))), r"thrust along $-z_b$", fontsize=8, color=C[1])
    arrow(ax, b + (-0.55, -0.3), b + (-0.55, -0.85), color="#444")
    ax.text(*(b + (-0.5, -0.82)), r"$m\mathbf{g}$", fontsize=8.5)
    arrow(ax, o + (0.05, 0.05), b + (-0.95, 0.05), color="#999", lw=0.9)
    ax.text(1.85, 1.62, r"position $\mathbf{p}$", fontsize=8, color="#666")
    # Unity (right)
    u = np.array([6.6, 0.75])
    ax.text(6.05, 2.55, "Unity (left-handed)", fontsize=8.5, weight="bold", color=C[4])
    arrow(ax, u, u + (0, 1.0), color=C[4]); ax.text(*(u + (0.06, 1.0)), r"$y_U$ Up", fontsize=8, color=C[4])
    arrow(ax, u, u + (0.85, 0), color=C[4]); ax.text(*(u + (0.62, -0.22)), r"$x_U$ East", fontsize=8, color=C[4])
    arrow(ax, u, u + (0.55, 0.5), color=C[4]); ax.text(*(u + (0.6, 0.5)), r"$z_U$ North", fontsize=8, color=C[4])
    ax.set_xlim(0, 7.9); ax.set_ylim(0.0, 2.75)
    save(fig, "f_frames")


def resistor(ax, x0, x1, y, n=6, h=0.08):
    xs = np.linspace(x0, x1, 2 * n + 1)
    ys = [y] + [y + (h if i % 2 else -h) for i in range(1, 2 * n)] + [y]
    ax.plot(xs, ys, color="#222", lw=1.2)


def f_motor_circuit():
    fig, ax = blank(6.4, 2.2)
    ax.plot([0, 0.6], [1, 1], color="#222", lw=1.2)
    resistor(ax, 0.6, 1.4, 1.0)
    ax.text(1.0, 1.15, r"$R$", ha="center", fontsize=9)
    ax.plot([1.4, 1.7], [1, 1], color="#222", lw=1.2)
    for k in range(4):
        ax.add_patch(Arc((1.82 + k * 0.24, 1.0), 0.24, 0.24, theta1=0, theta2=180, color="#222", lw=1.2))
    ax.text(2.18, 1.2, r"$L$", ha="center", fontsize=9)
    ax.plot([2.66, 3.1], [1, 1], color="#222", lw=1.2)
    ax.add_patch(Circle((3.1, 0.6), 0.32, fc="white", ec="#222", lw=1.2))
    ax.text(3.1, 0.6, r"$e = K_e\,\omega$", ha="center", va="center", fontsize=7.6)
    ax.plot([3.1, 3.1], [0.92, 1.0], color="#222", lw=1.2); ax.plot([3.1, 3.1], [0.28, 0.2], color="#222", lw=1.2)
    ax.plot([0, 3.1], [0.2, 0.2], color="#222", lw=1.2)
    ax.text(-0.1, 0.6, r"$V$" + "\n(ESC\naverage)", ha="right", va="center", fontsize=8)
    ax.plot([0, 0], [0.2, 1.0], color="#222", lw=1.2, ls=":")
    arrow(ax, (0.2, 1.0), (0.5, 1.0), color=C[1]); ax.text(0.22, 1.08, r"$I$", fontsize=9, color=C[1])
    ax.plot([3.42, 4.2], [0.6, 0.6], color="#555", lw=3)
    ax.text(3.75, 0.72, r"shaft $\omega$", fontsize=7.6)
    ax.add_patch(Ellipse((4.45, 0.6), 0.16, 1.1, fc="#dfe7f0", ec="#555"))
    ax.text(4.65, 1.05, r"rotor + prop  $J$", fontsize=8)
    ax.text(4.65, 0.75, r"motor torque $K_t (I-I_0)$", fontsize=7.6, color=C[2])
    ax.text(4.65, 0.47, r"prop load $k_Q\,\omega^2$", fontsize=7.6, color=C[1])
    ax.text(4.65, 0.2, r"$J\dot\omega = K_t(I-I_0) - k_Q\omega^2$", fontsize=8)
    ax.set_xlim(-0.7, 6.6); ax.set_ylim(0.05, 1.35)
    save(fig, "f_motor_circuit")


def f_motor_step():
    fig, ax = plt.subplots(figsize=(5.2, 2.5))
    d = Q10
    p, mo = d["prop"], d["motor"]
    dt = 1e-4
    t = np.arange(0, 0.25, dt)
    V0, V1 = hp["V"], hp["V"] * 1.25
    w = hp["w"]; ws = []
    for ti in t:
        V = V1 if ti >= 0.02 else V0
        I = (V - mo.Ke * w) / mo.R
        w += dt * (mo.Kt * (I - mo.I0) - p.kQ() * w * w) / mo.J
        ws.append(w)
    ws = np.array(ws) * 60 / (2 * math.pi)
    wend = steady_w(d, V1) * 60 / (2 * math.pi)
    lin = hp["rpm"] + (wend - hp["rpm"]) * (1 - np.exp(-np.maximum(t - 0.02, 0) / tau_m))
    ax.plot(t * 1000, ws, color=ACC, label="nonlinear model")
    ax.plot(t * 1000, lin, "--", color=C[1], lw=1.1, label=r"first-order, $\tau_m$ = %.0f ms" % (tau_m * 1000))
    ax.set_xlabel("time [ms]"); ax.set_ylabel("rotor speed [rpm]"); ax.legend(fontsize=7.5)
    ax.set_title("+25 % voltage step at hover (Q10 motor)", fontsize=8)
    save(fig, "f_motor_step")


OCV_S = np.array([0, .05, .1, .2, .3, .4, .5, .6, .7, .8, .9, 1.0])
OCV_V = np.array([3.30, 3.50, 3.60, 3.70, 3.75, 3.79, 3.83, 3.87, 3.92, 4.00, 4.08, 4.20])


def f_battery():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    s = np.linspace(0, 1, 200)
    a1.plot(s * 100, np.interp(s, OCV_S, OCV_V), color=ACC)
    a1.set_xlabel("state of charge [%]"); a1.set_ylabel("open-circuit voltage per cell [V]")
    a1.set_title("typical LiPo cell", fontsize=8)
    # discharge at constant power with Thevenin model, 4S 5000 mAh
    Q = 5.0 * 3600; R0, R1, C1 = 0.012 * 4, 0.008 * 4, 2000 / 4
    dt = 0.5; soc = 1.0; v1 = 0; tt, vv, ss = [], [], []
    P = Pbat_hover
    t = 0
    while soc > 0.02 and t < 3000:
        voc = 4 * np.interp(soc, OCV_S, OCV_V)
        # solve P = I*(voc - v1 - I R0)
        disc = (voc - v1) ** 2 - 4 * R0 * P
        I = ((voc - v1) - math.sqrt(max(disc, 0))) / (2 * R0)
        v1 += dt * (-v1 / (R1 * C1) + I / C1)
        soc -= I * dt / Q
        tt.append(t / 60); vv.append(voc - v1 - I * R0); ss.append(voc)
        t += dt
    a2.plot(tt, ss, "--", color="#888", lw=1, label="open-circuit")
    a2.plot(tt, vv, color=C[1], label="terminal (under load)")
    a2.axhline(4 * 3.5, color=C[3], ls=":", lw=0.9); a2.text(0.5, 4 * 3.5 + 0.1, "land-now threshold 3.5 V/cell", fontsize=7, color=C[3])
    a2.set_xlabel("hover time [min]"); a2.set_ylabel("pack voltage, 4S [V]"); a2.legend(fontsize=7)
    a2.set_title("Q10 hovering at %.0f W" % P, fontsize=8)
    fig.tight_layout()
    save(fig, "f_battery")


def f_battery_circuit():
    fig, ax = blank(5.6, 1.8)
    ax.add_patch(Circle((0.3, 0.6), 0.28, fc="white", ec="#222", lw=1.2))
    ax.text(0.3, 0.6, r"$V_{oc}(s)$", ha="center", va="center", fontsize=7.6)
    ax.plot([0.3, 0.3], [0.88, 1.1], color="#222", lw=1.2); ax.plot([0.3, 0.3], [0.32, 0.1], color="#222", lw=1.2)
    ax.plot([0.3, 0.8], [1.1, 1.1], color="#222", lw=1.2)
    resistor(ax, 0.8, 1.5, 1.1); ax.text(1.15, 1.25, r"$R_0$", ha="center")
    ax.plot([1.5, 2.0], [1.1, 1.1], color="#222", lw=1.2)
    ax.plot([2.0, 2.0], [0.85, 1.35], color="#222", lw=1.2)
    ax.plot([2.0, 2.3], [1.35, 1.35], color="#222", lw=1.2); resistor(ax, 2.3, 3.0, 1.35, n=5, h=0.06)
    ax.plot([3.0, 3.3], [1.35, 1.35], color="#222", lw=1.2); ax.text(2.65, 1.48, r"$R_1$", ha="center")
    ax.plot([2.0, 2.55], [0.85, 0.85], color="#222", lw=1.2); ax.plot([2.55, 2.55], [0.72, 0.98], color="#222", lw=1.5)
    ax.plot([2.7, 2.7], [0.72, 0.98], color="#222", lw=1.5); ax.plot([2.7, 3.3], [0.85, 0.85], color="#222", lw=1.2)
    ax.text(2.62, 0.6, r"$C_1$", ha="center")
    ax.plot([3.3, 3.3], [0.85, 1.35], color="#222", lw=1.2)
    ax.plot([3.3, 4.2], [1.1, 1.1], color="#222", lw=1.2); ax.plot([0.3, 4.2], [0.1, 0.1], color="#222", lw=1.2)
    ax.plot([4.2], [1.1], "o", color="#222", ms=4); ax.plot([4.2], [0.1], "o", color="#222", ms=4)
    ax.text(4.35, 0.6, r"$V_{term} = V_{oc} - I R_0 - V_1$", va="center", fontsize=8.4)
    arrow(ax, (3.6, 1.1), (3.95, 1.1), color=C[1]); ax.text(3.7, 1.18, r"$I$", color=C[1])
    ax.text(2.0, 0.25, r"$V_1$: polarisation (slow sag + recovery)", fontsize=7.4, color="#555")
    ax.set_xlim(-0.1, 6.6); ax.set_ylim(0, 1.6)
    save(fig, "f_battery_circuit")


def f_cascade():
    fig, ax = blank(7.4, 2.3)
    ys = 1.0
    xs = [0.55, 1.75, 3.0, 4.25, 5.5, 6.7]
    labels = ["position\ncontroller", "velocity\ncontroller", "thrust vector\n→ attitude", "attitude\ncontroller",
              "rate\ncontroller", "mixer +\nmotors"]
    for x, l in zip(xs, labels):
        blk(ax, (x, ys), 1.0, 0.62, l, fs=7.4)
    sig = [r"$\mathbf{v}_{sp}$", r"$\mathbf{a}_{sp}$", r"$q_{sp}, T$", r"$\boldsymbol{\omega}_{sp}$", r"$\boldsymbol{\tau}_{sp}$"]
    for i in range(5):
        arrow(ax, (xs[i] + 0.5, ys), (xs[i + 1] - 0.5, ys))
        ax.text((xs[i] + xs[i + 1]) / 2, ys + 0.1, sig[i], ha="center", fontsize=8)
    arrow(ax, (-0.3, ys), (0.05, ys)); ax.text(-0.35, ys + 0.1, r"$\mathbf{p}_{sp}$", fontsize=8)
    for i, (x, f) in enumerate(zip(xs[:5], ["≈1 rad/s", "≈2 rad/s", "", "≈8 rad/s", "≈40 rad/s"])):
        ax.text(x, ys - 0.48, f, ha="center", fontsize=7.2, color=C[1])
    ax.text(6.7, ys - 0.48, r"$\tau_m$≈%.0f ms" % (tau_m * 1000), ha="center", fontsize=7.2, color=C[1])
    ax.text(3.6, 0.12, "inner loops must be 3–5× faster than the loop that commands them (time-scale separation)",
            ha="center", fontsize=7.4, color="#444")
    ax.set_xlim(-0.5, 7.3); ax.set_ylim(0, 1.5)
    save(fig, "f_cascade")


def f_hover_response():
    """Planar quad (x, z, theta) with the cascade of Ch. 6: step of 5 m in x."""
    d = Q10
    m, J = d["m"], d["Jb"][1]
    dt = 0.0005
    t = np.arange(0, 7, dt)
    x = z = vx = vz = th = q = 0.0
    T1 = T2 = m * G / 2
    L = d["arm"] / math.sqrt(2) * 2 / 2
    tm = tau_m
    xs, ths, Ts = [], [], []
    kp_x, kv = 1.0, 2.2
    for ti in t:
        xsp = 5.0 if ti > 0.5 else 0.0
        vsp = np.clip(kp_x * (xsp - x), -6, 6)
        ax_sp = np.clip(kv * (vsp - vx), -6, 6)
        az_sp = 4.0 * (0 - z) * 1.5 - 3.0 * vz
        th_sp = -math.atan2(ax_sp, G - az_sp)     # NED-like planar: x forward, z down; pitch up -> -x accel
        th_sp = np.clip(th_sp, -math.radians(35), math.radians(35))
        Tsp = m * math.hypot(ax_sp, G - az_sp)
        q_sp = 8.0 * (th_sp - th)
        tau = J * 60.0 * (q_sp - q)
        Tc1 = np.clip(Tsp / 2 + tau / (2 * L), 0, NUM["Tmax_rotor"] * 2)
        Tc2 = np.clip(Tsp / 2 - tau / (2 * L), 0, NUM["Tmax_rotor"] * 2)
        T1 += dt * (Tc1 - T1) / tm                # small-signal thrust lag = tau_m
        T2 += dt * (Tc2 - T2) / tm
        Tt = T1 + T2
        axx = -Tt * math.sin(th) / m - 0.5 * RHO0 * d["CDA"] * vx * abs(vx) / m
        azz = G - Tt * math.cos(th) / m
        qd = (T1 - T2) * L / J
        vx += axx * dt; vz += azz * dt; x += vx * dt; z += vz * dt; q += qd * dt; th += q * dt
        xs.append(x); ths.append(math.degrees(th)); Ts.append(Tt)
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.4))
    a1.plot(t, xs, color=ACC); a1.axhline(5, ls=":", color="#888", lw=0.8)
    a1.set_xlabel("time [s]"); a1.set_ylabel("x position [m]"); a1.set_title("5 m step, cascaded P/PD loops", fontsize=8)
    a2.plot(t, ths, color=C[1]); a2.set_xlabel("time [s]"); a2.set_ylabel("pitch angle [deg]")
    a2.set_title("nose-down to accelerate, nose-up to brake", fontsize=8)
    fig.tight_layout()
    save(fig, "f_hover_response")


def f_fw_forces():
    fig, ax = blank(5.8, 2.9)
    g = math.radians(8)   # flight path
    a = math.radians(5)
    th = g + a
    o = np.array([0, 0])
    def R(v, ang):
        return np.array([v[0] * math.cos(ang) - v[1] * math.sin(ang), v[0] * math.sin(ang) + v[1] * math.cos(ang)])
    body = [R(p, th) for p in [(-1.2, -0.05), (0.9, -0.06), (1.1, 0), (0.9, 0.07), (-1.2, 0.05), (-1.35, 0.35), (-1.15, 0.35), (-1.0, 0.05)]]
    ax.add_patch(Polygon(body, fc="#dfe7f0", ec="#333"))
    ax.plot([-1.8, 1.8], [0, 0], ":", color="#999", lw=0.8); ax.text(1.5, -0.12, "horizon", fontsize=7, color="#777")
    v = R((1.6, 0), g); arrow(ax, o, v, color=C[2]); ax.text(*(v + (0.03, 0.03)), r"$V$ (flight path)", fontsize=8, color=C[2])
    ax.add_patch(Arc((0, 0), 2.4, 2.4, theta1=0, theta2=math.degrees(g), color=C[2])); ax.text(1.25, 0.06, r"$\gamma$", color=C[2])
    xb = R((1.9, 0), th); ax.plot([0, xb[0]], [0, xb[1]], "--", color="#555", lw=0.8)
    ax.add_patch(Arc((0, 0), 3.2, 3.2, theta1=math.degrees(g), theta2=math.degrees(th), color="#333")); ax.text(1.6, 0.42, r"$\alpha$")
    Lv = R((0, 1.0), g); arrow(ax, o, Lv, color=C[1]); ax.text(*(Lv + (0.04, 0)), r"$L$", color=C[1], fontsize=10)
    Dv = R((-0.55, 0), g); arrow(ax, o, Dv, color=C[3]); ax.text(*(Dv + (-0.2, 0.0)), r"$D$", color=C[3], fontsize=10)
    Tv = R((0.7, 0), th); arrow(ax, (0, 0.02), Tv + (0, 0.02), color=C[0]); ax.text(*(Tv + (0.0, 0.1)), r"$T$", color=C[0], fontsize=10)
    arrow(ax, o, (0, -0.95), color="#333"); ax.text(0.05, -0.95, r"$mg$", fontsize=10)
    ax.set_xlim(-1.9, 2.2); ax.set_ylim(-1.05, 1.15)
    save(fig, "f_fw_forces")


def f_fw_power():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    V = np.linspace(Vs * 0.98, 40, 200)
    P = np.array([fw_power(v)[0] for v in V])
    a1.plot(V, P, color=ACC, label="power required (aero)")
    a1.axvline(Vs, color=C[1], ls=":", lw=0.9); a1.text(Vs + 0.3, P.max() * 0.85, "stall\n%.1f m/s" % Vs, fontsize=7, color=C[1])
    i = int(np.argmin(P)); a1.plot(V[i], P[i], "o", color=C[2])
    a1.text(V[i] + 0.5, P[i] - 25, "min power (max endurance)", fontsize=7, color=C[2])
    j = int(np.argmin(P / V)); a1.plot([0, V[j] * 1.6], [0, P[j] * 1.6], ":", color="#666", lw=0.8)
    a1.plot(V[j], P[j], "s", color="#444", ms=4); a1.text(V[j] + 0.6, P[j] - 40, "min drag (max range)", fontsize=7)
    a1.set_xlim(0, 40); a1.set_ylim(0, P.max())
    a1.set_xlabel("airspeed [m/s]"); a1.set_ylabel("R-10 power [W]")
    phi = np.radians(np.linspace(5, 60, 100))
    for v, col in zip([18, 22, 30], C):
        a2.plot(np.degrees(phi), v ** 2 / (G * np.tan(phi)), color=col, label="%d m/s" % v)
    a2.set_yscale("log"); a2.set_xlabel(r"bank angle $\phi$ [deg]"); a2.set_ylabel("turn radius [m]"); a2.legend(fontsize=7)
    fig.tight_layout()
    save(fig, "f_fw_power")


def f_atmo():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    h = np.linspace(0, 4000, 100)
    rho = np.array([isa(x)[2] for x in h])
    a1.plot(rho, h, color=ACC); a1.set_xlabel(r"air density $\rho$ [kg/m³]"); a1.set_ylabel("altitude [m]")
    a1b = a1.twiny(); a1b.plot(rho / RHO0 * 100, h, alpha=0); a1b.set_xlabel("% of sea level", fontsize=7.5); a1b.grid(False)
    z = np.linspace(0.5, 150, 200)
    u10 = 8.0
    a2.plot(u10 * np.log(z / 0.05) / np.log(10 / 0.05), z, color=C[2], label=r"log law, $z_0$ = 5 cm (grass)")
    a2.plot(u10 * np.log(z / 0.5) / np.log(10 / 0.5), z, color=C[3], label=r"log law, $z_0$ = 0.5 m (scrub/village)")
    a2.plot(u10 * (z / 10) ** (1 / 7), z, "--", color="#666", lw=1.1, label="power law 1/7")
    a2.set_xlabel("mean wind [m/s] (8 m/s at 10 m)"); a2.set_ylabel("height [m]"); a2.legend(fontsize=6.8)
    a2.set_xlim(0, 15)
    fig.tight_layout()
    save(fig, "f_atmo")


def dryden_params(h_m, W20_ms):
    hft = max(h_m / 0.3048, 10.0)
    Lw = hft
    Lu = hft / (0.177 + 0.000823 * hft) ** 1.2
    sw = 0.1 * W20_ms
    su = sw / (0.177 + 0.000823 * hft) ** 0.4
    return Lu * 0.3048, Lw * 0.3048, su, sw


def f_dryden():
    rng = np.random.default_rng(7)
    h, W20, V = 50.0, 15 * 0.5144 * 1.0, 12.0
    Lu, Lw, su, sw = dryden_params(h, W20)
    dt = 0.02
    n = 30000
    a = math.exp(-V * dt / Lu)
    u = np.zeros(n)
    for k in range(1, n):
        u[k] = a * u[k - 1] + su * math.sqrt(1 - a * a) * rng.standard_normal()
    # w: second-order Dryden shaping (via two first-order states)
    from scipy import signal
    num = [su * 0 + sw * math.sqrt(Lw / (math.pi * V)) * math.sqrt(3) * Lw / V, sw * math.sqrt(Lw / (math.pi * V))]
    den = [(Lw / V) ** 2, 2 * Lw / V, 1]
    sysd = signal.cont2discrete((num, den), dt, method="bilinear")
    wn = rng.standard_normal(n) / math.sqrt(dt)
    w = signal.lfilter(sysd[0].ravel(), sysd[1], wn) * math.sqrt(math.pi)
    t = np.arange(n) * dt
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    sl = t < 60
    a1.plot(t[sl], u[sl], color=ACC, lw=1, label=r"$u_g$ (longitudinal)")
    a1.plot(t[sl], w[sl], color=C[1], lw=1, label=r"$w_g$ (vertical)")
    a1.set_xlabel("time [s]"); a1.set_ylabel("gust velocity [m/s]"); a1.legend(fontsize=7)
    a1.set_title("light turbulence, h = 50 m, V = 12 m/s", fontsize=8)
    f, Pxx = signal.welch(u, fs=1 / dt, nperseg=2048)
    Om = 2 * math.pi * f / V
    Phi = su ** 2 * 2 * Lu / math.pi / (1 + (Lu * Om) ** 2)       # per rad/m
    a2.loglog(f[1:], Pxx[1:], color=ACC, lw=1, label="simulated (Welch)")
    a2.loglog(f[1:], Phi[1:] * 2 * math.pi / V / 2 * 2, "--", color="#333", lw=1, label="Dryden spectrum")
    a2.set_xlabel("frequency [Hz]"); a2.set_ylabel(r"PSD of $u_g$ [(m/s)²/Hz]"); a2.legend(fontsize=7)
    fig.tight_layout()
    NUM["dryden_su"], NUM["dryden_sw"], NUM["dryden_Lu"], NUM["dryden_Lw"] = su, sw, Lu, Lw
    NUM["dryden_std_sim"] = float(np.std(u))
    save(fig, "f_dryden")


def f_rain_dsd():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    D = np.linspace(0.1, 6, 300)
    for R, col in zip([1, 5, 25, 100], C):
        a1.semilogy(D, 8000 * np.exp(-mp_lambda(R) * D), color=col, label="R = %g mm/h" % R)
    a1.set_ylim(1e-2, 1e4); a1.set_xlabel("drop diameter D [mm]"); a1.set_ylabel(r"$N(D)$ [m⁻³ mm⁻¹]"); a1.legend(fontsize=7)
    a1.set_title("Marshall–Palmer drop-size distribution", fontsize=8)
    a2.plot(D, vt(D), color=ACC)
    a2.set_xlabel("drop diameter D [mm]"); a2.set_ylabel("terminal fall speed [m/s]")
    a2.set_title("Atlas fit: 9.65 − 10.3 exp(−0.6 D)", fontsize=8)
    fig.tight_layout()
    save(fig, "f_rain_dsd")


def f_rain_effects():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.6))
    R = np.logspace(-0.3, 2.2, 100)
    vis = np.array([3.912 / rain_extinction(r) / 1000 for r in R])
    a1.loglog(R, vis, color=ACC)
    a1.set_xlabel("rain rate R [mm/h]"); a1.set_ylabel("meteorological visibility [km]")
    a1.set_title("visibility from drop extinction (Koschmieder)", fontsize=8)
    for f, col in zip([2.4, 5.8, 10, 20], C):
        d0 = 10.0
        out = []
        for r in R:
            g = gamma_rain(f, r)
            lo, hi = 0.01, d0
            for _ in range(60):
                mid = (lo + hi) / 2
                if 20 * math.log10(mid / d0) + g * mid > 0:
                    hi = mid
                else:
                    lo = mid
            out.append(lo / d0 * 100)
        a2.semilogx(R, out, color=col, label="%.1f GHz" % f)
    a2.set_xlabel("rain rate R [mm/h]"); a2.set_ylabel("max link range [% of clear-air]")
    a2.set_title("link with 10 km clear-air range, no extra margin", fontsize=8); a2.legend(fontsize=7)
    a2.set_ylim(0, 105)
    fig.tight_layout()
    save(fig, "f_rain_effects")


def f_rain_forces():
    fig, ax = plt.subplots(figsize=(5.6, 2.5))
    m = Q10["m"]
    W = m * G
    R = 50.0
    Wc = water_content(R)
    Phi = R / 3600.0
    A_top = 0.08
    items = [("weight of Q10", W), ("body drag at 20 m/s", 0.5 * RHO0 * Q10["CDA"] * 400),
             ("10 m/s gust on body", 0.5 * RHO0 * Q10["CDA"] * 100),
             ("rain impact, hover (50 mm/h)", Phi * A_top * 6.5), ("rain impact, 20 m/s (50 mm/h)", Wc * Q10["CDA"] * 400 + Phi * A_top * 6.5),
             ("water film mass (≈10 g)", 0.010 * G)]
    names = [i[0] for i in items][::-1]; vals = [i[1] for i in items][::-1]
    ax.barh(names, vals, color=[C[1] if "rain" in n or "water" in n else C[0] for n in names])
    ax.set_xscale("log"); ax.set_xlabel("force [N] (log scale)")
    for i, v in enumerate(vals):
        ax.text(v * 1.15, i, "%.3g N" % v, va="center", fontsize=7.2)
    ax.set_xlim(1e-3, 300)
    NUM["rain_impact_hover"] = Phi * A_top * 6.5
    NUM["rain_impact_20"] = Wc * Q10["CDA"] * 400 + Phi * A_top * 6.5
    save(fig, "f_rain_forces")


def f_aliasing():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.6))
    fps, Nb = 60.0, 2
    rpm = np.linspace(0, 8000, 4000)
    w = rpm * 2 * math.pi / 60
    per = 2 * math.pi / Nb
    d = (w / fps) % per
    d = np.where(d > per / 2, d - per, d)
    a1.plot(rpm, np.degrees(d) * fps / 360 * 60, color=ACC, lw=1)
    a1.set_xlabel("true rotor speed [rpm]"); a1.set_ylabel("apparent speed on screen [rpm]")
    a1.axvline(fps * 60 / (2 * Nb), color=C[1], ls=":", lw=1)
    a1.text(fps * 60 / (2 * Nb) + 100, 700, "Nyquist limit\n%.0f rpm" % (fps * 60 / (2 * Nb)), fontsize=7, color=C[1])
    a1.set_title("2-blade prop rendered at 60 fps", fontsize=8)
    r = np.linspace(0.12, 1, 100)
    c = 0.20 - 0.12 * r
    for Nb2, col in [(2, ACC), (3, C[1])]:
        a2.plot(r, np.minimum(1, Nb2 * c / (2 * math.pi * r)), color=col, label="%d blades" % Nb2)
    a2.set_xlabel("radial station r/R"); a2.set_ylabel("disc opacity = local solidity")
    a2.legend(fontsize=7); a2.set_title("time-averaged look of a fast rotor", fontsize=8)
    fig.tight_layout()
    save(fig, "f_aliasing")


def f_integrators():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.6))
    x = np.linspace(-3.2, 1, 400); y = np.linspace(-3, 3, 400)
    X, Y = np.meshgrid(x, y); Z = X + 1j * Y
    a1.contourf(X, Y, (np.abs(1 + Z) <= 1).astype(float), levels=[0.5, 1.5], colors=[C[1]], alpha=0.25)
    a1.contour(X, Y, np.abs(1 + Z), levels=[1], colors=[C[1]], linewidths=1.2)
    rk4 = np.abs(1 + Z + Z ** 2 / 2 + Z ** 3 / 6 + Z ** 4 / 24)
    a1.contour(X, Y, rk4, levels=[1], colors=[ACC], linewidths=1.4)
    a1.text(-1.5, 0.05, "Euler", color=C[1], fontsize=8, ha="center"); a1.text(-2.2, 2.2, "RK4", color=ACC, fontsize=8)
    a1.axhline(0, color="#999", lw=0.6); a1.axvline(0, color="#999", lw=0.6)
    a1.set_xlabel(r"Re($\lambda\,\Delta t$)"); a1.set_ylabel(r"Im($\lambda\,\Delta t$)"); a1.set_aspect("equal")
    a1.set_title("stable regions", fontsize=8)
    # error on a lightly damped oscillator (attitude loop): wn = 30 rad/s, zeta = 0.3, 2 s
    wn, ze = 30.0, 0.3
    def f(s):
        return np.array([s[1], -wn * wn * s[0] - 2 * ze * wn * s[1]])
    def exact(t):
        wd = wn * math.sqrt(1 - ze * ze)
        return math.exp(-ze * wn * t) * (math.cos(wd * t) + ze * wn / wd * math.sin(wd * t))
    dts = np.logspace(-4, -1.6, 12)
    for name, col in [("Euler", C[1]), ("semi-implicit Euler", C[3]), ("RK4", ACC)]:
        errs = []
        for dt in dts:
            s = np.array([1.0, 0.0]); n = int(0.5 / dt)
            for _ in range(n):
                if name == "Euler":
                    s = s + dt * f(s)
                elif name == "semi-implicit Euler":
                    v = s[1] + dt * (-wn * wn * s[0] - 2 * ze * wn * s[1]); s = np.array([s[0] + dt * v, v])
                else:
                    k1 = f(s); k2 = f(s + dt / 2 * k1); k3 = f(s + dt / 2 * k2); k4 = f(s + dt * k3)
                    s = s + dt / 6 * (k1 + 2 * k2 + 2 * k3 + k4)
            errs.append(min(abs(s[0] - exact(n * dt)) + 1e-16, 10))
        a2.loglog(dts * 1000, errs, "o-", color=col, ms=3, lw=1.2, label=name)
    a2.set_xlabel("time step [ms]"); a2.set_ylabel("error after 0.5 s"); a2.legend(fontsize=7)
    a2.set_title(r"oscillator $\omega_n$ = 30 rad/s, $\zeta$ = 0.3", fontsize=8)
    fig.tight_layout()
    save(fig, "f_integrators")


def f_multirate():
    fig, ax = plt.subplots(figsize=(6.6, 2.1))
    rows = [("physics (RK4)", 1000, C[0]), ("rate loop", 500, C[1]), ("attitude loop", 250, C[2]),
            ("position / velocity", 50, C[3]), ("guidance & scheduler", 10, C[4]), ("replay log / viewer", 30, C[5])]
    T = 0.1
    for i, (n, hz, col) in enumerate(rows):
        ts = np.arange(0, T, 1 / hz)
        ax.vlines(ts, i - 0.32, i + 0.32, color=col, lw=0.7 if hz >= 250 else 1.6)
        ax.text(T * 1.01, i, "%d Hz" % hz, va="center", fontsize=7.5)
    ax.set_yticks(range(len(rows))); ax.set_yticklabels([r[0] for r in rows])
    ax.set_xlim(0, T * 1.08); ax.invert_yaxis(); ax.set_xlabel("time [s]"); ax.grid(axis="y", visible=False)
    save(fig, "f_multirate")


def f_architecture():
    fig, ax = blank(8.0, 3.6)
    ax.set_xlim(0, 10.2); ax.set_ylim(0, 4.6)
    ax.add_patch(Rectangle((0.1, 0.1), 6.5, 4.4, fc="#fafbfc", ec="#9aa7b4", ls="--"))
    ax.text(0.25, 4.25, "Core (engine-independent C#, deterministic, runs headless)", fontsize=8, color="#555")
    blk(ax, (1.4, 3.5), 2.2, 0.6, "Scenario, Missions,\nStrategies (scheduler)", fc="#f5f2fa", ec=C[4], fs=7.0)
    blk(ax, (4.6, 3.5), 3.2, 0.6, "Simulation loop\n(fixed dt, multi-rate)", fs=7.2)
    blk(ax, (1.4, 2.3), 2.2, 0.75, "Flight/IFlightModel\nL1 | L2", fs=7.2, fc="#fdeeee", ec=C[1])
    blk(ax, (4.0, 2.3), 2.0, 0.75, "Flight/Propulsion\nRotor·Motor·Battery", fs=7.0, fc="#fdeeee", ec=C[1])
    blk(ax, (5.95, 2.3), 1.1, 0.75, "Flight/\nControl", fs=7.0, fc="#fdeeee", ec=C[1])
    blk(ax, (1.4, 1.0), 2.2, 0.75, "Env/Atmosphere, Wind\n(mean, shear, Dryden)", fs=7.0, fc="#eef7ee", ec=C[2])
    blk(ax, (4.0, 1.0), 2.0, 0.75, "Env/Rain\nR(t), visibility", fs=7.0, fc="#eef7ee", ec=C[2])
    blk(ax, (5.95, 1.0), 1.1, 0.75, "Comms/\nLink", fs=7.0, fc="#eef7ee", ec=C[2])
    blk(ax, (8.6, 3.0), 2.9, 0.8, "Trace / replay log\npose, ω per rotor, SoC, rain", fs=7.0, fc="#fbf6ec", ec=C[3])
    blk(ax, (8.6, 1.5), 2.9, 0.95, "Unity viewer\nblades (ψ from ω), blur discs,\nrain particles, lens drops", fs=7.0, fc="#f2f6fa", ec=ACC)
    blk(ax, (8.6, 0.45), 2.9, 0.5, "Experiment runner (batch, L1)", fs=7.0, fc="#f5f2fa", ec=C[4])
    for a, b in [((2.5, 3.5), (3.0, 3.5)), ((4.0, 3.2), (1.6, 2.68)), ((4.4, 3.2), (4.0, 2.68)), ((5.0, 3.2), (5.95, 2.68)),
                 ((1.4, 1.38), (1.4, 1.92)), ((4.0, 1.38), (4.0, 1.92)), ((5.95, 1.38), (5.95, 1.92)),
                 ((6.2, 3.5), (7.15, 3.15)), ((8.6, 2.6), (8.6, 1.98)), ((6.6, 0.45), (7.15, 0.45))]:
        arrow(ax, a, b)
    ax.text(5.1, 1.5, "rain → link\nmargin", fontsize=6.8, color=C[2])
    arrow(ax, (5.0, 1.0), (5.4, 1.0), color=C[2])
    save(fig, "f_architecture")


def l1_sim(L=600.0, vmax=22.0, d=Q10, dt=0.02):
    """L1 point mass: thrust-limited acceleration, drag, energy from the forward-flight power curve."""
    m = d["m"]; x = v = 0.0; E = 0.0; t = 0.0
    xs, vs, es, ts = [], [], [], []
    amax = math.sqrt((4 * NUM["Tmax_rotor"] * 0.8) ** 2 - (m * G) ** 2) / m
    amax = min(amax, G * math.tan(math.radians(35)))
    while x < L and t < 120:
        vsp = min(vmax, math.sqrt(max(0, 2 * 0.5 * amax * (L - x))) + 0.3)
        a = np.clip(2.2 * (vsp - v), -amax, amax)
        drag = 0.5 * RHO0 * d["CDA"] * v * abs(v) / m
        v += (a) * dt
        x += v * dt
        P = quad_power(abs(v))["P"] + m * abs(a) * abs(v) * 0.0
        E += P / (hp["eta_m"] * Q10["eta_esc"]) * dt
        t += dt
        xs.append(x); vs.append(v); es.append(E / 3600); ts.append(t)
    return np.array(ts), np.array(xs), np.array(vs), np.array(es)


def l2_planar(L=600.0, vmax=22.0, d=Q10, dt=0.0005):
    m, J = d["m"], d["Jb"][1]
    Lm = d["arm"] / math.sqrt(2)
    p, mo = d["prop"], d["motor"]
    x = z = vx = vz = th = q = 0.0
    w = np.array([hp["w"]] * 2)
    E = 0.0; t = 0.0
    xs, vs, es, ts = [], [], [], []
    amax = G * math.tan(math.radians(35))
    k = 0
    while x < L and t < 120:
        vsp = min(vmax, math.sqrt(max(0, 2 * 0.5 * amax * (L - x))) + 0.3)
        ax_sp = np.clip(2.2 * (vsp - vx), -amax, amax) + 0.5 * RHO0 * d["CDA"] * vx * abs(vx) / m
        az_sp = 6.0 * (0 - z) - 4.0 * vz
        th_sp = np.clip(-math.atan2(ax_sp, G - az_sp), -math.radians(35), math.radians(35))
        Tsp = m * math.hypot(ax_sp, G - az_sp) / 2      # per "side" (2 rotors each)
        tau = J * 60.0 * (8.0 * (th_sp - th) - q)
        Tc = np.array([Tsp / 2 + tau / (4 * Lm), Tsp / 2 - tau / (4 * Lm)])     # per rotor (front pair, rear pair)
        Tc = np.clip(Tc, 0.05, NUM["Tmax_rotor"])
        wc = np.sqrt(Tc / p.kT())
        # motor voltage command from steady-state inverse, then true dynamics
        Vc = np.clip(mo.R * (p.kQ() * wc ** 2 / mo.Kt + mo.I0) + mo.Ke * wc, 0, Q10["Vbat"])
        # induced-velocity correction of thrust in forward flight (Glauert) - computed for both pairs
        Vxy = abs(vx * math.cos(th) + vz * math.sin(th)); Vz_ax = -(vx * math.sin(th)) * 0 + (vx * -math.sin(th) - vz * math.cos(th)) * -1
        Th = p.kT() * w ** 2
        I = (Vc - mo.Ke * w) / mo.R
        w = w + dt * (mo.Kt * (I - mo.I0) - p.kQ() * w ** 2) / mo.J
        Tt = 2 * Th.sum()
        axx = -Tt * math.sin(th) / m - 0.5 * RHO0 * d["CDA"] * vx * abs(vx) / m
        azz = G - Tt * math.cos(th) / m
        qd = 2 * (Th[0] - Th[1]) * Lm / J
        vx += axx * dt; vz += azz * dt; x += vx * dt; z += vz * dt; q += qd * dt; th += q * dt
        Pel = 2 * float(np.sum(Vc * np.maximum(I, 0)))
        E += Pel / Q10["eta_esc"] * dt
        t += dt
        k += 1
        if k % 40 == 0:
            xs.append(x); vs.append(vx); es.append(E / 3600); ts.append(t)
    return np.array(ts), np.array(xs), np.array(vs), np.array(es)


def f_validation():
    t1, x1, v1, e1 = l1_sim()
    t2, x2, v2, e2 = l2_planar()
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    a1.plot(t1, v1, color=ACC, label="L1 point mass")
    a1.plot(t2, v2, "--", color=C[1], label="L2 planar rigid body + motors")
    a1.set_xlabel("time [s]"); a1.set_ylabel("ground speed [m/s]"); a1.legend(fontsize=7)
    a1.set_title("600 m dash, Q10, no wind", fontsize=8)
    a2.plot(t1, e1, color=ACC, label="L1: %.1f s, %.2f Wh" % (t1[-1], e1[-1]))
    a2.plot(t2, e2, "--", color=C[1], label="L2: %.1f s, %.2f Wh" % (t2[-1], e2[-1]))
    a2.set_xlabel("time [s]"); a2.set_ylabel("battery energy used [Wh]"); a2.legend(fontsize=7)
    fig.tight_layout()
    NUM["val_t1"], NUM["val_t2"], NUM["val_e1"], NUM["val_e2"] = t1[-1], t2[-1], e1[-1], e2[-1]
    save(fig, "f_validation")


def f_endurance():
    fig, (a1, a2) = plt.subplots(1, 2, figsize=(6.8, 2.5))
    V = np.linspace(0.5, 30, 80)
    for pl, col in zip([0, 0.4, 0.8], C):
        P = np.array([quad_power(v, payload=pl)["P"] for v in V]) / (hp["eta_m"] * Q10["eta_esc"])
        a1.plot(V, Q10["Ebat"] * Q10["usable"] / P * 60, color=col, label="+%.1f kg" % pl)
    a1.set_xlabel("airspeed [m/s]"); a1.set_ylabel("endurance [min]"); a1.legend(fontsize=7, title="extra payload", title_fontsize=7)
    for wnd, col in zip([0, 5, 10], C):
        rng_ = []
        for v in V:
            P = quad_power(v)["P"] / (hp["eta_m"] * Q10["eta_esc"])
            gs = v - wnd
            rng_.append(max(gs, 0) * Q10["Ebat"] * Q10["usable"] * 3600 / P / 1000)
        a2.plot(V, rng_, color=col, label="%d m/s headwind" % wnd)
    a2.set_xlabel("airspeed [m/s]"); a2.set_ylabel("range [km]"); a2.legend(fontsize=7)
    fig.tight_layout()
    save(fig, "f_endurance")


def f_vrs_inflow():
    pass


if __name__ == "__main__":
    for fn in [f_overview, f_fidelity, f_airfoil, f_clalpha, f_streamtube, f_momentum_climb, f_bladeelement, f_inflow_radial,
               f_thrust_rpm, f_power_speed, f_ground_effect, f_quadx, f_frames, f_motor_circuit, f_motor_step, f_battery,
               f_battery_circuit, f_cascade, f_hover_response, f_fw_forces, f_fw_power, f_atmo, f_dryden,
               f_rain_dsd, f_rain_effects, f_rain_forces, f_aliasing, f_integrators, f_multirate, f_architecture,
               f_validation, f_endurance]:
        fn()
        print("ok", fn.__name__)
    for k in sorted(NUM):
        print("%-18s %.5g" % (k, NUM[k]))
