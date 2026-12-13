---
tags: [capitol, radio]
---

# 5. Legătura radio și canalele de comunicație

← [[04_Algoritmi_de_ghidare_si_control]] · Următorul: [[06_Razboi_electronic_si_bruiaj]]

## 5.1 Resursa partajată

Stația de control (GCS, catarg de 30 m) comunică cu roiul printr-un set de $M$ **canale radio identice, semi-duplex**: la un moment dat, un canal transportă transmisia unei singure cereri. Valori: $M \in [2, 8]$, implicit $M = 4$.

Pentru o cerere nu se modelează octeți și rate de bit, ci direct **durata de canal** $C$ de care are nevoie (secunde). Ca ordin de mărime: o încărcare de imagini de $3{,}5$–$5$ s pe o legătură descendentă de $15$–$25$ Mbps corespunde la câțiva megaocteți.

## 5.2 Mecanica unui pas

Pasul de simulare este $\Delta t = 0{,}05$ s ([[02_Modelul_simularii]]). Pentru alocare:

1. Din mulțimea cererilor active se păstrează doar cele ale dronelor **cu acoperire radio** (secțiunea 5.4).
2. Se aleg primele $\min(M_{disp}, n)$ cereri după comparatorul strategiei ([[08_Planificarea_resursei_radio]]).
3. O cerere care nu avea canal ocupă primul canal liber și își mărește timpul rămas cu $H$.
4. Fiecare cerere deservită își reduce `Remaining` cu $\Delta t$.
5. Când `Remaining` ajunge la $0$ cererea e completată; dacă a trecut de termen, se înregistrează și o ratare.

Cererile *Hard* și *Firm* sunt scoase de pe canal la termen; cele *Soft* continuă.

## 5.3 Costul de handover

Ori de câte ori o cerere primește un canal (la prima pornire sau după preemțiune), pierde timp pentru sincronizare și acordare pe frecvență:

$$
C_{ef} = C + n_{porniri} \cdot H, \qquad H = 0{,}2 \ \text{s}
$$

unde $n_{porniri}$ este numărul de ocupări ale unui canal. Fără preemțiune $n = 1$. Fiecare preemțiune adaugă încă $H$ la costul cererii, deci penalizează strategiile care schimbă des canalul (în special Round-Robin, [[08_Planificarea_resursei_radio]]).

**Capacitatea efectivă** pe un interval de lungime $W$ cu $M_{disp}$ canale, când se plătește un handover la fiecare cuantă $\delta$:

$$
S_{ef} = M_{disp}\, W \cdot \frac{\delta}{\delta + H}
$$

Pentru $\delta = 1$ s și $H = 0{,}2$ s, aproximativ $83\%$ din capacitate rămâne utilă.

## 5.4 Acoperirea radio

O dronă poate folosi un canal **numai dacă este conectată** (`Linked`), adică dacă ajunge la GCS direct sau printr-un releu. Altfel, cererea ei așteaptă, oricât de sus ar fi clasată.

| Legătură | Distanță maximă | Condiție |
|---|---|---|
| Dronă – GCS (direct) | $450$ m | linie de vedere |
| Dronă – releu | $650$ m | linie de vedere |
| Releu – GCS (backhaul) | $1300$ m | linie de vedere; releul trebuie să fie *în stație* |

Regula, recalculată la fiecare $0{,}25$ s:

$$
\text{Linked}(d) = \text{Viu}(d) \land \Bigl[ \text{Ajunge}(d, \text{GCS}, 450) \ \lor\ \exists\, r \in \text{Relee} : \bigl( \text{Ajunge}(r, \text{GCS}, 1300) \land \text{Ajunge}(d, r, 650) \bigr) \Bigr]
$$

cu releul $r$ viu și $t \ge t_{os}(r)$. Releul însuși este conectat dacă ajunge la GCS.

### Linia de vedere

Predicatul $\text{Ajunge}(a, b, \rho)$ cere $\lVert a - b \rVert \le \rho$ și linie de vedere liberă. Linia de vedere eșantionează terenul din $25$ în $25$ m:

$$
\text{LOS}(a, b) = \bigwedge_{i=1}^{n-1} \Bigl[ \mathrm{Ground}\bigl(p_i\bigr) \le h_a + (h_b - h_a)\tfrac{i}{n} - 0{,}5 \Bigr], \qquad n = \max\left(2, \left\lceil \tfrac{d_{orizontal}}{25} \right\rceil\right)
$$

### Relieful

Terenul este o sumă de dealuri netede:

$$
\mathrm{HillHeight}(x, z) = h \cdot S(t), \qquad t = 1 - \frac{\rho}{r}, \quad \rho = \lVert (x, z) - (x_h, z_h) \rVert, \quad S(t) = 3t^2 - 2t^3
$$

(zero pentru $\rho \ge r$), plus platoul pe care stă poziția inamică: $32 \cdot \bigl(1 - \mathrm{Smooth}(45, 380, d)\bigr)$. Harta implicită are șapte dealuri mari și **Dealul 45** (centru $(-250, 240)$, rază $230$ m, înălțime $45$ m), așezat între GCS și avanpostul prietenos: zona de aruncare a avanpostului este în **umbră radio** și are nevoie de releu.

### Rolul releelor

| Situație | Rezultat (20 de seminți, EDF, $M = 4$) |
|---|---|
| 3 relee, poziții planificate | țintă confirmată la $46{,}1$ s; succes $95\%$ |
| 3 relee în jurul GCS | confirmare la $60{,}8$ s; succes $95\%$ |
| fără relee | confirmare la $95{,}1$ s; succes $0\%$ |

Fără relee, dronele Recon sunt conectate doar când trec prin arcul orbitei aflat la mai puțin de $450$ m de GCS (ținta e la $700$ m de GCS, iar orbitele au razele $300$–$420$ m); în rest imaginile nu pot fi încărcate. Pozițiile planificate contează, nu doar prezența releelor ([[04_Algoritmi_de_ghidare_si_control]]).

## 5.5 Specificații descriptive ale transceiverelor

Aceste valori descriu aparatele, dar **nu intră în calcule**: în model, legătura este binară (distanță plus linie de vedere).

| Clasă | Bandă | Antenă | Debit tipic | Putere |
|---|---|---|---|---|
| Kamikaze | 2,4 GHz, FHSS (comandă) | cloverleaf polarizat circular | 128 kbps comandă, 2 Mbps video | 1,0 W (30 dBm) |
| Recon | 5,8 GHz, video digital | 2 antene tip lamă | 15–25 Mbps | 2,5 W (34 dBm) |
| Releu | 2,4 / 5,8 GHz | dipol omni de 0,4 m + 4 patch-uri | 50 Mbps agregat | 5,0 W (37 dBm) |
| Logistică | 868–915 MHz | monopol | 19,2 kbps | 0,5 W (27 dBm) |

### Referință teoretică: bugetul de legătură

Un model continuu ar folosi ecuația Friis și raportul semnal-interferență-zgomot:

$$
\mathrm{SINR} = \frac{P_{tx}\, G_{tx}\, G_{rx}\, \left(\dfrac{\lambda}{4\pi R}\right)^2}{N_0 B + P_{jam}\, G_{jam}\, G_{rx}\, \left(\dfrac{\lambda}{4\pi R_{jam}}\right)^2}
$$

Simulatorul **nu implementează** acest calcul; bruiajul este modelat ca pierdere de canale ([[06_Razboi_electronic_si_bruiaj]]). Formula e menționată doar ca direcție de rafinare ([[13_Concluzii_si_directii_viitoare]]).

## 5.6 Mărimi derivate

**Capacitate oferită** pe $[0, T]$:

$$
S(T) = \int_0^T M_{disp}(t)\, dt
$$

**Utilizarea canalelor** (metrica din [[12_Experimente_si_rezultate]]):

$$
U = \frac{\text{secunde-canal ocupate}}{\text{secunde-canal disponibile}} = \frac{\int_0^T \sum_{c=0}^{M-1} \mathbb{1}[\text{canal } c \text{ ocupat}]\, dt}{\int_0^T M_{disp}(t)\, dt}
$$

**Timpul de așteptare** al cererii $i$: $W_i = t_{prima\,pornire,i} - r_i$; din el se calculează media, percentila 95 și maximul.
