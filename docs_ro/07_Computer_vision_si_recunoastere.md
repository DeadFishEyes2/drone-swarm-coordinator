---
tags: [capitol, cv]
---

# 7. Computer vision și recunoaștere

← [[06_Razboi_electronic_si_bruiaj]] · Următorul: [[08_Planificarea_resursei_radio]]

## 7.1 Rolul recunoașterii

Dronele kamikaze **nu pornesc** până când ținta nu este confirmată. Șase drone Recon orbitează deasupra poziției, fac seturi de imagini și le încarcă prin canale. Un detector evaluează fiecare set; evidența se acumulează, iar la depășirea unui prag ($\theta = 0{,}95$) ținta este confirmată la momentul $T_c$, care **declanșează lovitura** ([[09_Lovirea_simultana_ToT]]).

Consecința centrală: $T_c$ depinde de **ce imagini au reușit să treacă prin canale**, deci de strategia de planificare ([[08_Planificarea_resursei_radio]]).

## 7.2 Camera de pe drona Recon

| Parametru | Valoare |
|---|---|
| Câmp vizual orizontal (HFOV) $\theta_H$ | $14^\circ$ (zoom îngust) |
| Rezoluție | $640 \times 640$ px (cadru pătrat) |
| Eroare de pointare $\sigma$ | $1{,}5^\circ$ pe fiecare axă |
| Dimensiunea țintei | $L = 8$ m (un vehicul) |

**Rezoluție unghiulară** (IFOV) și **distanța între eșantioane pe sol** (GSD):

$$
\mathrm{IFOV} = \frac{\theta_H}{W_{px}} = \frac{14^\circ \cdot \pi/180}{640} \approx 0{,}382 \ \text{mrad/px}, \qquad \mathrm{GSD} = R_{sl} \cdot \mathrm{IFOV}
$$

La $R_{sl} = 450$ m: $\mathrm{GSD} \approx 0{,}172$ m/px.

### Pixeli pe țintă

Formula exactă din cod (geometria unei proiecții perspective):

$$
px = \frac{L \cdot W_{px}}{2\, R_{sl}\, \tan(\theta_H / 2)}
$$

Cu $L = 8$ m, $W_{px} = 640$, $\theta_H = 14^\circ$ ($\tan 7^\circ = 0{,}1228$): $px \approx 20\,851 / R_{sl}$.

| $R_{sl}$ [m] | 354 | 450 | 588 |
|---|---|---|---|
| $px$ | 58,9 | 46,3 | 35,5 |

Pe orbitele reale ([[03_Modelarea_fizica_si_cinematica_dronelor]]), $R_{sl} \in [354, 588]$ m, deci ținta ocupă $35$–$59$ px, adică mult peste pragul de $9$ px al detectorului.

### Geometria unui set de imagini

Imaginea este făcută în momentul lansării cererii de încărcare, din poziția dronei de pe orbită. Se rețin: poziția camerei $(X, Y, Z)$ față de țintă, distanța oblică $R_{sl} = \sqrt{X^2 + Y^2 + Z^2}$, unghiul de ridicare

$$
\epsilon = \operatorname{atan2}\!\left(Y,\ \sqrt{X^2 + Z^2}\right)
$$

și erorile de pointare $\epsilon_{pan}, \epsilon_{tilt} \sim \mathcal{N}(0, \sigma^2)$.

Pe orbitele nominale, unghiul de ridicare este între $\sim 35^\circ$ și $47^\circ$ (de exemplu pentru $R = 300$, $H = 260$: $\arctan(260/360) = 35{,}8^\circ$ … $\arctan(260/240) = 47{,}3^\circ$), deci **penalizarea de ridicare mică nu se activează** pe aceste orbite.

## 7.3 Detectorul statistic calibrat

Rulările în lot (mii de misiuni) nu pot folosi rețeaua neuronală reală: ar cere GPU, randare 3D și Python. Se folosește un **model analitic**, ale cărui parametri sunt ajustați pe detectorul real (`Tools/CV/calibrate.py`).

### Răspunsul logistic în pixeli (idee din criteriile Johnson)

$$
q_{baz} = \frac{Q_{max}}{1 + \exp\!\left(\dfrac{P_{50} - px}{P_s}\right)}
$$

| Parametru | Valoare | Semnificație |
|---|---|---|
| $Q_{max}$ | $0{,}870$ | încredere maximă într-o privire |
| $P_{50}$ | $9{,}0$ px | pixeli la care încrederea este jumătate din maxim |
| $P_s$ | $1{,}0$ px | lățimea tranziției |

### Penalizări

1. **Unghi de ridicare mic**: dacă $\epsilon < 20^\circ$, $q \leftarrow 0{,}71\, q$ (taluzuri și vegetație ascund vehiculele).
2. **Eroarea de pointare** $\varepsilon = \sqrt{\epsilon_{pan}^2 + \epsilon_{tilt}^2}$, cu $\theta_H/2 = 7^\circ$:
   - dacă $\varepsilon > 7^\circ$: ținta este în afara cadrului, $q \leftarrow 0{,}05\, q$;
   - dacă $4{,}2^\circ < \varepsilon \le 7^\circ$: ținta e parțial tăiată, $q \leftarrow q\,\Bigl[1 - 0{,}7\,\dfrac{\varepsilon - 4{,}2}{2{,}8}\Bigr]$ (scade liniar până la $30\%$).
3. **Zgomot** uniform $\pm 0{,}06$, apoi $q \leftarrow \mathrm{clamp}(q + U(-0{,}06;\ 0{,}06),\ 0,\ 0{,}99)$.

Cum $\epsilon_{pan}$ și $\epsilon_{tilt}$ sunt gaussiene independente, $\varepsilon$ urmează o distribuție Rayleigh:

$$
P(\varepsilon > a) = \exp\!\left(-\frac{a^2}{2\sigma^2}\right) \quad \Rightarrow \quad P(\varepsilon > 4{,}2^\circ) \approx 2{,}0\%, \quad P(\varepsilon > 7^\circ) \approx 2 \cdot 10^{-5}
$$

Penalizările de pointare sunt deci **rare**, iar la geometria nominală o privire dă $q \approx 0{,}87 \pm 0{,}06$.

### Calibrare

Parametrii au fost ajustați prin regresie neliniară pe $400$ de vederi aleatoare randate, comparate cu scorurile detectorului real. Eroarea medie pătratică raportată (RMS) este $0{,}042$ (valoare din documentația existentă; scriptul `calibrate.py` nu a fost rerulat la redactarea acestui capitol).

```
python Tools/CV/calibrate.py --csv Tools/CV/calibration.csv --plot calibration.png --write
```

## 7.4 Fuziunea evidențelor din mai multe priviri

O singură privire poate da fals negativ (camuflaj, strălucire, tremur de gimbal). Se acumulează deci evidența. Dacă $q_i$ este scorul celui de-al $i$-lea set încărcat și privirile sunt independente condiționat de starea țintei:

$$
c_k = 1 - \prod_{i=1}^{k} (1 - q_i), \qquad c_k = c_{k-1} + q_k (1 - c_{k-1}), \quad c_0 = 0
$$

Echivalent în formă aditivă: $\ln(1 - c_k) = \sum_i \ln(1 - q_i)$. Ținta este confirmată la primul $k$ cu $c_k \ge \theta$; momentul $T_c$ este cel în care **s-a terminat încărcarea** acelei imagini.

> [!important] Numai imaginile ajunse contează
> Un set de imagini care așteaptă în bufferul dronei nu aduce nicio informație stației. Funcția `Identification.FromRun` parcurge evenimentele `Complete` ale cererilor `ImageUpload`, în ordinea terminării. Prin aceasta, strategia de planificare influențează direct $T_c$.

### Numărul minim de priviri

Cu $q$ aproximativ constant, pragul se atinge când $(1 - q)^n \le 1 - \theta$:

$$
n \ge \frac{\ln(1 - \theta)}{\ln(1 - \bar q)} = \frac{\ln 0{,}05}{\ln 0{,}13} \approx 1{,}47 \ \Rightarrow \ n = 2
$$

O singură privire **nu poate** confirma ținta: $q \le \min(0{,}99,\ 0{,}87 + 0{,}06) = 0{,}93 < 0{,}95$. Sunt necesare cel puțin două seturi de imagini. Cu două priviri tipice, $c_2 = 1 - 0{,}13^2 \approx 0{,}983$.

**Exemplu.** $q_1 = 0{,}86$, $q_2 = 0{,}89$: $c_1 = 0{,}86 < 0{,}95$, iar $c_2 = 1 - 0{,}14 \cdot 0{,}11 = 0{,}9846 \ge 0{,}95$. Ținta este confirmată la momentul terminării celei de-a doua încărcări.

### Estimarea lui $T_c$

Drona $j$ ajunge pe stație la $t_{os} = 30 + 7j + U(0, 6)$ s și lansează prima cerere la $t_{os} + U(0, 4)$ s, cu durata $C \sim U(3{,}5; 5{,}0)$ plus $H = 0{,}2$ s. Dacă primele două seturi vin de la dronele $0$ și $1$ și canalele sunt libere:

$$
T_c \approx E[t_{os,1}] + E[U(0,4)] + E[C] + H = (30 + 7 + 3) + 2 + 4{,}25 + 0{,}2 \approx 46{,}5 \ \text{s}
$$

ceea ce corespunde valorii măsurate, $T_c = 46{,}1$ s în medie ([[12_Experimente_si_rezultate]]), cu $2{,}0$ priviri folosite.

### Dependența de strategie și de acoperire

| Situație (20 de seminți) | $T_c$ mediu |
|---|---|
| Orice strategie, $M = 4$, relee planificate | $46{,}1$ s |
| EDF, $M = 2$ | $50{,}4$ s |
| RoundRobin, $M = 2$ | $47{,}7$ s |
| Relee în jurul GCS | $60{,}8$ s |
| Fără relee | $95{,}1$ s |

La $M = 4$ traficul de recunoaștere este încă ușor (înainte de lovitură nu există cereri de lovitură), deci strategiile nu diferă. Acoperirea radio influențează mult mai puternic.

Dacă ținta nu este confirmată până la `ReconHorizon` $= 240$ s, lovitura este anulată și misiunea eșuează.

## 7.5 Detectorul real: YOLO

Pe lângă modelul statistic există lanțul complet cu rețea neuronală, folosit de vizualizator:

```mermaid
sequenceDiagram
    participant U as Cameră Recon (randare 640×640)
    participant S as cv_server.py (YOLO11n)
    participant C as Identification (nucleu)
    U->>S: POST /detect (JPEG)
    S-->>U: detecții [clasă, încredere, casetă], ms
    U->>C: filtrare pe zona țintă (45 m)
    C->>C: q = max(încredere în zonă), c = 1−(1−c)(1−q)
    C-->>U: țintă confirmată dacă c ≥ 0,95
```

### Zona indicată și alarmele false

Stația nu cunoaște poziția exactă, ci o estimare: o **zonă de interes cu raza de $45$ m**. Scorul unui set de imagini este încrederea maximă a detecțiilor `military_vehicle` ale căror centre cad în poligonul zonei (proiectat în cadru):

$$
q = \max\bigl\{ d.\text{conf} \ \bigm|\ d.\text{cls} = \text{military\_vehicle} \ \land\ \text{centrul}(d) \in \text{Zona} \bigr\}
$$

Orice detecție militară cu încredere $\ge 0{,}25$ **în afara zonei** este o alarmă falsă și nu intră în fuziune.

### Setul de date sintetic

Imaginile de antrenament sunt generate și etichetate automat din lumea 3D: aproximativ $1\,200$ de cadre, repartizate astfel: $30\%$ pasaje peste poziția întărită (raze $300$–$600$ m, înălțimi $200$–$400$ m, ridicare $15^\circ$–$65^\circ$), $60\%$ convoaie aleatoare de vehicule militare și civile și $10\%$ scene fără vehicule (negative dificile). Clasele sunt `military_vehicle` și `civilian_vehicle`; vehiculele civile sunt distractori deliberați, ca să nu se lovească ținte necombatante.

Casetele de etichetare sunt calculate din vârfurile mesh-ului proiectate în cadru; se elimină casetele vizibile sub $30\%$ sau mai mici de $3$ px:

$$
\text{vizibil} = \frac{\operatorname{Arie}(\text{caseta tăiată})}{\operatorname{Arie}(\text{caseta netăiată})} \ge 0{,}30
$$

### Antrenare și rezultate raportate

Modelul este YOLO11n (variantă mică, pre-antrenat pe COCO), ajustat fin. Rezultatele raportate în documentația existentă, pe un set de validare de $172$ de imagini:

| Metrică | Valoare |
|---|---|
| mAP@50 | $0{,}987$ |
| AP@50 `military_vehicle` | $0{,}994$ |
| AP@50 `civilian_vehicle` | $0{,}980$ |
| Precizie / revocare | $0{,}964$ / $0{,}922$ |
| mAP@50–95 | $0{,}800$ |

> [!warning] Limitare
> Aceste valori sunt preluate din documentația existentă și nu au fost reverificate aici. Detectorul a fost antrenat **înaintea** adăugării stratului de luptă (camion cu tun antiaerian, tufișuri, dealuri noi) și nu a fost reantrenat. Rezultatele din [[12_Experimente_si_rezultate]] folosesc modelul statistic, nu YOLO.

## 7.6 Limitări

- Fuziunea presupune priviri **independente**; privirile succesive de pe aceeași orbită sunt corelate, deci pragul este atins mai repede decât în realitate.
- Un singur tip de țintă ($L = 8$ m) în modelul statistic.
- Nu există alarme false în modelul statistic; ele apar doar în lanțul real.
- Detectorul real nu a fost reantrenat după modificările de scenă.
