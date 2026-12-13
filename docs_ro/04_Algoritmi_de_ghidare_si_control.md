---
tags: [capitol, ghidare]
---

# 4. Algoritmi de ghidare și control

← [[03_Modelarea_fizica_si_cinematica_dronelor]] · Următorul: [[05_Legatura_radio_si_canalele_de_comunicatie]]

## 4.1 Ghidarea este în buclă deschisă

În nucleu **nu există o buclă de control cu reacție** (PID, navigație proporțională sau altele). Fiecare dronă urmează un plan de zbor calculat înainte de rulare ([[03_Modelarea_fizica_si_cinematica_dronelor]]), iar „ghidarea” înseamnă **cum se calculează acest plan** astfel încât misiunea să fie coerentă:

- dronele kamikaze să sosească în același moment;
- releele să ajungă la stații care acoperă ce trebuie;
- dronele de logistică să fie deasupra zonei de aruncare când cer autorizația;
- loviturile să fie repartizate rațional pe ținte.

Singurul „control” cu reacție este de natura **misiunii**, nu a zborului: o dronă care nu obține la timp o transmisie vitală abandonează misiunea (secțiunea 4.7).

> [!note] Un principiu de proiectare
> „Canalul și inamicul decid ce devine drona, dar nu îi îndoaie niciodată traiectoria.” Datorită lui, pozițiile sunt funcții pure de timp și rulările sunt reproductibile.

## 4.2 Calculul sosirii simultane

Fie $T_c$ momentul confirmării țintei ([[07_Computer_vision_si_recunoastere]]). Cu recunoaștere condiționată (`ReconGated`):

$$
T_l = T_c, \qquad T_{arr} = T_c + T_{tr}, \qquad T_{tr} = 60 \ \text{s}
$$

Dronele din prima undă (cele care suprimă apărarea) sosesc mai devreme cu $\Delta_{SEAD} = 25$ s:

$$
T_{a,i} = \begin{cases} T_{arr} - 25 & \text{dacă drona } i \text{ este în unda 0} \\ T_{arr} & \text{altfel} \end{cases}
$$

Pentru fiecare dronă, lansarea este comună $T_l$, deci durata zborului este $\Delta T_i = T_{a,i} - T_l$ și viteza **calculată**:

$$
v_i = \frac{D_i}{\Delta T_i}, \qquad D_i = \lVert \mathbf{P}_{a,i} - \mathbf{P}_{s,i} \rVert
$$

Unda 0: $\Delta T = 35$ s, unda 1: $\Delta T = 60$ s. Dispersia timpilor de sosire în interiorul unei unde este nulă prin construcție; imprecizia vine doar din probabilitatea de doborâre și din abandon.

> [!warning] Fezabilitate neverificată
> Codul nu verifică dacă $v_i$ este realizabilă pentru tipul de dronă. Cu locurile de lansare din model, $v_i \le 24{,}7$ m/s, deci realist pentru un FPV, dar o scurtare mare a lui $T_{tr}$ ar cere o verificare $v_i \le v_{max}$.

Momeala de asalt sosește la $T_{a} = T_{a,min} - 6$ s, cu $T_{a,min}$ prima sosire a kamikazelor, ca să tragă primele focuri.

## 4.3 Urmărirea terenului și profilul vertical

Înălțimea este controlată față de sol, nu absolut ([[03_Modelarea_fizica_si_cinematica_dronelor]]):

$$
y = \mathrm{Ground}(x, z) + \mathrm{AGL}(t)
$$

Profilul kamikazelor este urcare lină, croazieră la $C$ și plonjare terminală cu $\mathrm{dive} = \mathrm{Smooth}(0{,}86, 1, f)^{1{,}25}$. Exponentul $1{,}25 > 1$ face ca drona să rămână mai sus mai mult timp și să coboare mai abrupt spre sfârșit, ceea ce reduce timpul petrecut jos, unde armele inamice trag cel mai eficient.

## 4.4 Menținerea pe orbită

Pentru Recon, ghidarea pe orbită este doar o avansare a unghiului:

$$
\alpha(t) = \varphi + \omega\,(t - t_{os}), \qquad \omega = \frac{v}{R}
$$

Ordinea fazelor: tranzit rectiliniu cu urcare, intrare pe orbită la $t_{os}$, loiter circular. Imaginile se fac din $t_{os}$ încolo, la fiecare $T_{recon} = 15$ s.

## 4.5 Menținerea stației releului

Algoritmul de zbor al releului:

1. Calculează $T_{tot} = D / v_r$.
2. Alege timpul rămas $t_r = \max(12,\ T_{tot} - 45)$: releul decolează cu un avans de maximum $45$ s față de ceasul misiunii.
3. Plasează drona, la $t = 0$, la fracția $f_0 = 1 - t_r / T_{tot}$ din drum.
4. Zboară în linie dreaptă până la stația $S$, apoi staționează.
5. Din momentul $t_r$, releul este *în stație* (`OnStation`) și poate retransmite.

Avansul este o convenție de scenariu: releele sunt primele care decolează, ca stațiile îndepărtate să fie ocupate înainte ca Recon să aibă nevoie de ele.

## 4.6 Planificatoare

### 4.6.1 Planificatorul de relee (`RelayPlanner`)

Alege stațiile prin **maximizare lacomă a acoperirii**, una câte una.

**Puncte de cerere** (locurile unde misiunea are nevoie de legătură), fiecare cu o pondere $W$:

| Grup | Puncte | Pondere $W$ |
|---|---|---|
| Orbitele Recon | 3 inele × 16 puncte | 1,0 |
| Apropierea kamikazelor | 9 unghiuri × 2 raze (150 și 260 m de țintă), la 45 m AGL | 2,0 |
| Zona de aruncare a avanpostului | 1 punct la 12 m AGL | 12,0 |
| Apropierea peste Dealul 45 | 1 punct la 30 m AGL | 3,0 |

Zona de aruncare are pondere mare, deoarece este în umbra radio a Dealului 45 și are nevoie de releu.

**Candidați**: grilă de 50 m, $x \in [-700, 700]$, $z \in [-100, 950]$, la două înălțimi $\mathrm{AGL} \in \{110, 170\}$ m. Un candidat se păstrează dacă:
1. ajunge la GCS prin legătura de backhaul (distanță $\le 1300$ m, linie de vedere);
2. este la cel puțin $420$ m de țintă;
3. acoperă cel puțin un punct de cerere (distanță $\le 650$ m, linie de vedere).

**Riscul** dat de apărarea inamică în vizibilitate directă, la distanța $r$ de țintă:

$$
p_k = \begin{cases} 0{,}08\left(1 - \dfrac{r}{900}\right)^2 & \text{dacă } r < 900 \text{ și există linie de vedere} \\[4pt] 0 & \text{altfel} \end{cases}
$$

**Câștigul** unui candidat $c$ (cu $\mathcal{C}(c)$ mulțimea punctelor acoperite):

$$
G(c) = \Bigl(\sum_{i \in \mathcal{C}(c)} W_i \cdot \bigl(0{,}12 \text{ dacă } i \text{ e deja acoperit, altfel } 1\bigr)\Bigr) \cdot \bigl(1 - \min(0{,}9,\ 30\,p_k(c))\bigr)
$$

La fiecare pas se alege $c^* = \arg\max G(c)$, punctele sale devin acoperite, iar candidatul este golit (un al doilea releu în același loc nu aduce nimic). Pentru harta implicită și trei relee, rezultă stațiile $(0, 0)$, $(-600, 950)$ și $(700, 750)$, toate la $170$ m. Rezultatele sunt memorate (nu depind de sămânță).

Varianta de comparație `NearGcs` pune releele pe un cerc de $120$ m în jurul GCS, la $100$ m înălțime, la unghiuri $90^\circ + i \cdot 360^\circ / n$.

### 4.6.2 Planificatorul loviturii (`StrikePlanner`)

Repartizează cele $k$ drone pe țintele inamice. **Loviturile planificate** pe o țintă sunt $1$ dacă $P_{kill} \ge 0{,}8$, altfel $2$.

| Plan | Regula |
|---|---|
| `Balanced` | Țintele cu amenințare $\ge 0{,}8$ (tun antiaerian, radar) în unda 0; apoi restul în ordinea valorii |
| `ThreatFirst` | Toate țintele cu amenințare, în ordinea amenințării; cele cu amenințare $\ge 0{,}5$ în unda 0 |
| `ValueFirst` | Țintele în ordinea valorii, toate într-o singură undă |

Dronele rămase după ce planul s-a epuizat dublează țintele cele mai valoroase.

*Exemple derivate din algoritm* (garnizoana „Company”, $k = 8$):

| Plan | Repartizare |
|---|---|
| Balanced | Tun AA (1), Radar (1) în unda 0; Tanc 1, 2, 3 câte 2 în unda 1 |
| ThreatFirst | Tun AA (1), Radar (1), 2 cuiburi de mitralieră (1 fiecare) în unda 0; Cazemata (2), un Tanc (2) |
| ValueFirst | Tancurile 1, 2, 3 (câte 2), Lansatorul (1), Radarul (1), toate într-o singură undă |

Ponderea unei cereri a unui kamikaze (folosită de strategia `MissionValue`, [[08_Planificarea_resursei_radio]]):

$$
W = V \cdot P_{kill} + 600 \cdot \text{Amenințare}
$$

## 4.7 Controlul misiunii: mașina de stări a unui kamikaze

```mermaid
stateDiagram-v2
    [*] --> PeSol: invizibil pentru inamic
    PeSol --> Cerere1: T_l = T_c (țintă confirmată)
    Cerere1 --> InZbor: transmisă la timp (termen r1+12)
    Cerere1 --> Abandon: ratată (Firm) → legătură pierdută
    InZbor --> Aprobare: r2 = T_a − U(22 la 28)
    Aprobare --> InZbor2: transmisă (termen T_a − 12)
    Aprobare --> Abandon: ratată (Firm)
    InZbor2 --> Finala: r3 = T_a − U(14 la 18)
    Finala --> Terminala: transmisă (termen T_a − 6)
    Finala --> Abandon: ratată (Hard)
    Terminala --> Impact: T_a, dacă e în viață
    InZbor --> Doborat: foc inamic
    InZbor2 --> Doborat
    Terminala --> Doborat
    Impact --> [*]
    Abandon --> [*]
    Doborat --> [*]
```

Regula de abandon (`OnMiss`): dacă o cerere cu `LosesDroneOnMiss` își ratează termenul, drona trece în starea „legătură pierdută”, iese din misiune, iar cererile ei rămase se anulează. Un kamikaze **reușește** doar dacă toate cele trei cereri s-au terminat la timp **și** a lovit ținta.

La impact (moment $T_a$), ținta este distrusă cu probabilitatea $P_{kill}$ (0,5 pentru tanc, 0,9 pentru lansator, radar și tun AA etc.; [[10_Stratul_de_lupta]]).

## 4.8 Limitări și direcții

- Nu există ghidare terminală pe obiectiv (navigație proporțională) și nu există un interceptor funcțional; tipul este definit, dar nefolosit.
- Nu se modelează evitarea dronelor între ele.
- Viteza de croazieră a kamikazelor este dedusă din timp, nu din performanțele aparatului.
- Replanificarea în zbor (de exemplu reasignarea unui kamikaze rămas fără țintă) nu există; planul este fix.
