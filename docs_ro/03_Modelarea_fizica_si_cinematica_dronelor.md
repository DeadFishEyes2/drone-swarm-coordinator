---
tags: [capitol, fizica]
---

# 3. Modelarea fizică și cinematica dronelor

← [[02_Modelul_simularii]] · Următorul: [[04_Algoritmi_de_ghidare_si_control]]

> [!note] Versiune LaTeX
> Aceleași formule, cu demonstrații și grafice, sunt în [`docs/referat/capitolul3_formule.tex`](../docs/referat/capitolul3_formule.tex).

## 3.1 Principiul modelului

Modelul este **cinematic**: poziția fiecărei drone este o funcție de timp stabilită înainte de rulare,

$$
\mathbf{p}_i(t) = \bigl(x_i(t),\, z_i(t),\, \mathrm{AGL}_i(t)\bigr),
$$

iar simularea nu integrează forțe, masă, tracțiune sau consum de baterie. Planificatorul de canale și inamicul decid ce se întâmplă cu o dronă (legătură pierdută, doborâre), dar nu îi modifică traiectoria.

**De ce este suficient.** Fizica zborului intervine prin trei efecte: poziția dronei (acoperire radio, vizibilitate pentru inamic, geometria imaginilor), momentul sosirii la țintă și momentul în care drona încetează să zboare. Avantaj suplimentar: determinismul și viteza rulărilor Monte Carlo.

## 3.2 Teren și înălțime deasupra solului

Drona își păstrează înălțimea **deasupra solului** (AGL, *above ground level*):

$$
y(t) = \mathrm{Ground}\bigl(x(t), z(t)\bigr) + \mathrm{AGL}(t)
$$

deci urmărește relieful. Aceeași funcție $\mathrm{Ground}$ intervine la liniile de vedere ([[05_Legatura_radio_si_canalele_de_comunicatie]], [[10_Stratul_de_lupta]]).

### Funcția de netezire

$$
\mathrm{Smooth}(e_0, e_1, x) = 3u^2 - 2u^3, \qquad u = \mathrm{clamp}\!\left(\frac{x - e_0}{e_1 - e_0},\, 0,\, 1\right)
$$

**Lemă.** Pentru $S(u) = 3u^2 - 2u^3$ pe $[0,1]$:
1. $S(0) = 0$, $S(1) = 1$;
2. $S'(u) = 6u(1-u) \ge 0$ (crescătoare);
3. $S'(0) = S'(1) = 0$;
4. $\max S' = S'(1/2) = 3/2$;
5. $S(1-u) = 1 - S(u)$.

*Demonstrație.* (1) $S(1) = 3 - 2 = 1$. (2) $S'(u) = 6u - 6u^2$. (3) rezultă din forma factorizată. (4) $S''(u) = 6 - 12u = 0$ pentru $u = 1/2$. (5) $S(1-u) = (1-u)^2(1+2u) = 1 - 3u^2 + 2u^3$. ∎

Pe domeniul original, $\dfrac{d}{dx}\mathrm{Smooth} = \dfrac{6u(1-u)}{e_1 - e_0}$. Derivata nulă la capete elimină salturile vitezei verticale la trecerea dintre faze.

## 3.3 Traiectorii pe puncte de trecere

Releele și dronele de logistică urmează puncte $(T_k, x_k, z_k, \mathrm{AGL}_k)$, $T_0 < T_1 < \dots < T_n$. Pentru $T_i \le t < T_{i+1}$:

$$
\lambda = \frac{t - T_i}{T_{i+1} - T_i}, \qquad
\begin{pmatrix} x \\ z \\ \mathrm{AGL} \end{pmatrix}
= (1-\lambda) \begin{pmatrix} x_i \\ z_i \\ \mathrm{AGL}_i \end{pmatrix}
+ \lambda \begin{pmatrix} x_{i+1} \\ z_{i+1} \\ \mathrm{AGL}_{i+1} \end{pmatrix}
$$

După $T_n$, drona rămâne în ultimul punct. Este considerată în zbor doar dacă $\mathrm{AGL} > 0{,}5$ m. Viteza orizontală pe un segment este constantă: $v_i = \dfrac{\lVert \Delta(x,z) \rVert}{T_{i+1} - T_i}$.

## 3.4 Drona kamikaze (și momeala de asalt)

Notații: $\mathbf{P}_s$ punctul de lansare, $\mathbf{P}_a$ punctul de țintire, $T_l$ lansarea, $T_a$ sosirea, $C \in [38, 55]$ m înălțimea de croazieră (aleatoare pe dronă), $A = 2$ m înălțimea de impact.

**Progresul zborului și poziția orizontală** (linie dreaptă):

$$
f(t) = \mathrm{clamp}\!\left(\frac{t - T_l}{T_a - T_l},\, 0,\, 1\right), \qquad
x = x_s + (x_a - x_s) f, \quad z = z_s + (z_a - z_s) f
$$

**Înălțimea deasupra solului:**

$$
\mathrm{cruise}(f) = C \cdot \mathrm{Smooth}(0,\, 0{,}07,\, f)
$$
$$
\mathrm{dive}(f) = \bigl[\mathrm{Smooth}(0{,}86,\, 1,\, f)\bigr]^{1{,}25}
$$
$$
\mathrm{AGL}(f) = \mathrm{cruise}(f) + \bigl(A - \mathrm{cruise}(f)\bigr)\,\mathrm{dive}(f)
$$

| Fază | Interval $f$ | Comportament |
|---|---|---|
| Urcare | $[0;\ 0{,}07]$ | AGL crește lin de la $0$ la $C$ |
| Croazieră | $[0{,}07;\ 0{,}86]$ | $\mathrm{AGL} = C$ |
| Plonjare | $[0{,}86;\ 1]$ | AGL scade de la $C$ la $A$ |

Fazele nu se suprapun: $\mathrm{dive} = 0$ pentru $f \le 0{,}86$ și $\mathrm{cruise} = C$ pentru $f \ge 0{,}07$. Funcția este continuă, iar $\mathrm{dive}(f) \sim u^{2{,}5}$ lângă $u = 0$ o face și derivabilă la intrarea în plonjare.

### Viteza rezultă din timpul impus

Viteza **nu este un parametru**, ci rezultă din condiția de sosire la moment fixat:

$$
v_h = \frac{\lVert \mathbf{P}_a - \mathbf{P}_s \rVert}{T_a - T_l} = \frac{D}{T_a - T_l}
$$

Toate dronele pornesc la $T_l$ și sosesc la $T_a$, deci fiecare zboară cu viteza potrivită distanței sale (detalii în [[09_Lovirea_simultana_ToT]]). Durata este $T_a - T_l = 60$ s; drona din prima undă (suprimarea apărării) sosește cu $25$ s mai devreme, deci are $35$ s.

Locurile de lansare sunt uniforme în $x_s \in [-330, 330]$ m, $z_s \in [-100, 200]$ m, iar ținta e în jur de $(0, 700)$ m, deci $D \in [500, 865]$ m:

| Undă | Durată | Viteză orizontală |
|---|---|---|
| Principală | 60 s | $8{,}3 \ldots 14{,}4$ m/s |
| Suprimare | 35 s | $14{,}3 \ldots 24{,}7$ m/s |

**Exemplu.** Start $(-200, 50)$, țintă $(0, 700)$: $D = \sqrt{200^2 + 650^2} \approx 680$ m, deci $v_h \approx 11{,}3$ m/s (sau $19{,}4$ m/s). La $f = 0{,}93$, $u = 0{,}5$, $\mathrm{dive} = 0{,}5^{1{,}25} \approx 0{,}420$, deci pentru $C = 45$ m: $\mathrm{AGL} = 45 + (2 - 45)\cdot 0{,}420 \approx 26{,}9$ m.

### Viteza verticală și unghiul de plonjare

În plonjare, cu $u = (f - 0{,}86)/0{,}14$:

$$
\frac{d\,\mathrm{dive}}{df} = \frac{1{,}25}{0{,}14}\, S(u)^{0{,}25}\, 6u(1-u) =: g(u), \qquad g_{max} \approx 11{,}58 \ \text{(la } u \approx 0{,}574\text{)}
$$

$$
\lvert \dot{\mathrm{AGL}} \rvert_{max} = \frac{(C - A)\, g_{max}}{T_a - T_l}, \qquad
\tan\gamma_{max} = \frac{(C - A)\, g_{max}}{D}
$$

Unghiul maxim nu depinde de durata zborului, ci doar de $C$, $A$ și $D$. Pentru $C = 45$ m, $D = 680$ m: $\tan\gamma_{max} = 0{,}732 \Rightarrow \gamma_{max} \approx 36{,}2^\circ$; viteza verticală maximă este $8{,}3$ m/s (sau $14{,}2$ m/s pentru $35$ s).

### Momeala de asalt

Folosește aceeași formulă. Diferențe: sosește cu $6$ s înaintea primei sosiri, $C \in [55, 70]$ m, ținta e o zonă de $\pm 30$ m în jurul poziției inamice și $A = 12$ m.

## 3.5 Drona de recunoaștere

Drona zboară din apropierea GCS spre o **orbită circulară** deasupra țintei. Pentru drona cu indicele $j$:

$$
R = 300 + 60\,(j \bmod 3) \ \text{m}, \quad H = 260 + 40\,(j \bmod 3) \ \text{m}, \quad v = 18 \ \text{m/s}
$$
$$
c_z = -60 \ \text{m}, \quad \varphi \sim U[0, 2\pi), \quad t_{os} = 30 + 7j + U(0, 6) \ \text{s}
$$

Coordonatele sunt relative la țintă: $x_w = X_T + x$, $z_w = Z_T + z$.

### Tranzit ($t < t_{os}$)

Linie dreaptă de la lansare $(x_s, z_s)$ la punctul de intrare $E = (R\cos\varphi,\ c_z + R\sin\varphi)$:

$$
f = \frac{t}{t_{os}}, \quad x = x_s + (E_x - x_s) f, \quad z = z_s + (E_z - z_s) f, \quad y = 30 + (H - 30)\min(1,\ 1{,}5 f)
$$

Drona atinge înălțimea $H$ la $f = 2/3$. Viteza de tranzit rezultă: $v_{tr} = \lVert E - (x_s, z_s) \rVert / t_{os}$.

*Exemplu* ($j = 0$, $R = 300$, $t_{os} \approx 33$ s, lansare în $(0, -700)$): pentru $\varphi = -\pi/2$, $E = (0, -360)$, distanță $340$ m, $v_{tr} \approx 10$ m/s; pentru $\varphi = +\pi/2$, $E = (0, 240)$, distanță $940$ m, $v_{tr} \approx 28$ m/s.

### Pe orbită ($t \ge t_{os}$)

$$
\alpha(t) = \varphi + \frac{v}{R}(t - t_{os}), \quad x = R\cos\alpha, \quad y = H, \quad z = c_z + R\sin\alpha
$$

La $t_{os}$ poziția coincide cu $E$, dar direcția vitezei este discontinuă (drumul drept devine tangentă). Mărimile mișcării circulare uniforme:

$$
\omega = \frac{v}{R}, \qquad T_{orb} = \frac{2\pi R}{v}, \qquad a_c = \frac{v^2}{R}
$$

| $j \bmod 3$ | $R$ [m] | $H$ [m] | $\omega$ [rad/s] | $T_{orb}$ [s] | $a_c$ [m/s²] |
|---|---|---|---|---|---|
| 0 | 300 | 260 | 0,0600 | 104,7 | 1,08 |
| 1 | 360 | 300 | 0,0500 | 125,7 | 0,90 |
| 2 | 420 | 340 | 0,0429 | 146,6 | 0,77 |

### Distanța de la cameră la țintă (*slant range*)

Cu $(x, y, z) = (R\cos\alpha,\ H,\ c_z + R\sin\alpha)$:

$$
d^2 = R^2 + H^2 + c_z^2 + 2 c_z R \sin\alpha
$$

Cu $c_z = -60$ m, extremele sunt la $\sin\alpha = \pm 1$:

$$
d_{min} = \sqrt{(R - 60)^2 + H^2}, \qquad d_{max} = \sqrt{(R + 60)^2 + H^2}
$$

| $R$ [m] | $d_{min}$ [m] | $d_{max}$ [m] |
|---|---|---|
| 300 | 353,8 | 444,1 |
| 360 | 424,3 | 516,1 |
| 420 | 495,2 | 588,2 |

Aceste valori determină câți pixeli ocupă ținta ([[07_Computer_vision_si_recunoastere]]).

**Momeala de acoperire** (rol *Screen*) imită un Recon, dar zboară mai jos și mai aproape: $R = 250 + 40j$, $H = 200 + 25j$, $v = 20$ m/s, $t_{os} = 26 + 6j + U(0, 4)$ s.

## 3.6 Drona releu

Releul zboară în linie dreaptă cu $v_r = 15$ m/s spre o stație $S = (x_S, z_S, \mathrm{AGL}_S)$, apoi staționează. Notații: $D$ distanța orizontală de la decolare la stație, $T_{tot} = D / v_r$.

Releele decolează primele; la începutul misiunii au deja un **avans de $45$ s**:

$$
t_r = \max(12,\ T_{tot} - 45), \qquad f_0 = 1 - \frac{t_r}{T_{tot}}
$$

$t_r$ este timpul rămas până la stație, iar $f_0$ fracția de drum deja parcursă la $t = 0$:

$$
\mathbf{P}(0) = \mathbf{P}_{dec} + (\mathbf{S} - \mathbf{P}_{dec}) f_0, \qquad
\mathrm{AGL}(0) = 30 + (\mathrm{AGL}_S - 30)\min(1,\ 3 f_0)
$$

Apoi interpolare liniară până la $t_r$, după care drona rămâne în $S$ (de aici „în stație”, adică poate retransmite).

**Lemă.** Dacă $T_{tot} \ge 12$ s, viteza releului este exact $v_r$. *Demonstrație:* distanța rămasă este $D(1 - f_0) = D\,t_r / T_{tot}$, parcursă în $t_r$, deci viteza este $D / T_{tot} = v_r$. ∎

Dacă $T_{tot} < 12$ s, releul urcă de la $0{,}6$ m la $30$ m în $4$ s și ajunge în stație la $8$ s.

*Exemple.* $D = 600$ m: $T_{tot} = 40$ s, $t_r = 12$ s, $f_0 = 0{,}7$. $D = 1500$ m: $T_{tot} = 100$ s, $t_r = 55$ s, $f_0 = 0{,}45$, $\mathrm{AGL}(0) = \mathrm{AGL}_S$ (deoarece $3 f_0 > 1$).

## 3.7 Drona de logistică

Curse dus-întors între platforma GCS $\mathbf{P}_p = (9, -6)$ și zona de aruncare $\mathbf{P}_z = (-452, 412)$, cu $v_l = 16$ m/s:

$$
D = \sqrt{461^2 + 418^2} \approx 622 \ \text{m}, \qquad T_{zb} = \frac{D}{v_l} \approx 38{,}9 \ \text{s}
$$

Cu $T_d$ momentul plecării:

| Moment | Eveniment | Poziție | AGL [m] |
|---|---|---|---|
| $T_d$ | decolare | platformă | 0 |
| $T_d + 5$ | a urcat | platformă | 35 |
| $T_d + 5 + T_{zb}$ | deasupra zonei | zonă | 35 |
| $T_{ar} = T_d + 9 + T_{zb}$ | a coborât (hover) | zonă | 12 |
| $T_{pl} = T_{ar} + 14$ | a livrat; urcă | zonă | 12 |
| $T_{pl} + 4$ | a urcat | zonă | 35 |
| $T_{pl} + 4 + T_{zb}$ | deasupra platformei | platformă | 35 |
| $T_{rev} = T_{pl} + 9 + T_{zb}$ | aterizare | platformă | 0 |

$$
T_d^{(k+1)} = T_{rev}^{(k)} + 16, \qquad T_{cursă} = 2\,T_{zb} + 48 \approx 126 \ \text{s}
$$

Verificare: $T_{rev} - T_d = 2 T_{zb} + 32$, la care se adaugă pauza de $16$ s. Vitezele verticale: urcare $35/5 = 7$ m/s; coborâre la zonă $23/4 = 5{,}75$ m/s; aterizare $35/5 = 7$ m/s. Prima plecare a dronei $j$: $T_d^{(0)} = 6 + 13j$ s. Se planifică curse cât timp $T_d + T_{zb} + 20 < T_{sim}$:

$$
N_{curse} = \left\lceil \frac{T_{sim} - T_{zb} - 20 - T_d^{(0)}}{T_{cursă}} \right\rceil
$$

În hover, la $T_{ar} - 2$ s, drona cere pe un canal o **autorizație de aruncare** (durată $1{,}5$ s, termen $T_{pl} - 4$ s). Fără ea la timp, se întoarce cu marfa ([[08_Planificarea_resursei_radio]], [[10_Stratul_de_lupta]]).

## 3.8 Atitudinea dronei

Orientarea (necesară camerei de la bord) se reconstituie din viteză, prin diferențe centrale cu $h = 0{,}25$ s:

$$
\mathbf{v}(t) = \frac{\mathbf{p}(t + h) - \mathbf{p}(t - h)}{2h}
$$

Prin dezvoltare Taylor, eroarea este $\dfrac{h^2}{6}\dddot{\mathbf{p}}(t) + O(h^4)$.

| Mărime | Formula |
|---|---|
| Azimut | $\psi = \mathrm{atan2}(v_x, v_z)$ dacă $v_h > 0{,}3$ m/s; altfel valoarea anterioară |
| Viteza de viraj | $\dot\psi \approx \mathrm{wrap}(\psi_b - \psi_a)/h$ ($\psi_a$ pe $[t-h, t]$, $\psi_b$ pe $[t, t+h]$) |
| Înclinare laterală | $\varphi_b = \arctan\!\left(\dfrac{v_h \dot\psi}{g}\right)$, $g = 9{,}81$ m/s² |
| Unghiul traiectoriei | $\gamma = \arctan\!\left(\dfrac{-v_y}{\max(0{,}1,\ v_h)}\right)$ ($\gamma > 0$ la coborâre) |
| Tangaj, aripă fixă | $\theta = \gamma$ |
| Tangaj, multirotor | $\theta = \mathrm{clamp}(1{,}6\,v_h,\ 0^\circ,\ 32^\circ) + 0{,}85\max(0, \gamma)$ |

Limite ale înclinării: $\lvert\varphi_b\rvert \le 45^\circ$ la aripă fixă, $\le 30^\circ$ la multirotor.

**Formula înclinării** provine din viraj coordonat: $L\cos\varphi_b = mg$ și $L\sin\varphi_b = m v_h \dot\psi$, deci $\tan\varphi_b = v_h\dot\psi / g$.

*Verificare pe orbită:* direcția vitezei se rotește cu $\omega h$ în $h$, deci $\dot\psi = \omega = v/R$ exact și $v_h\dot\psi = v^2/R$. Pentru $v = 18$ m/s: $\varphi_b = \arctan(v^2/(Rg)) \approx 6{,}3^\circ$ ($R = 300$), $5{,}2^\circ$ ($360$), $4{,}5^\circ$ ($420$).

*Exemplu de tangaj, kamikaze în plonjare* ($\gamma_{max} = 36{,}2^\circ$): unda principală ($v_h = 11{,}3$): $\theta = 18{,}1 + 30{,}8 \approx 48{,}9^\circ$; unda de suprimare ($v_h = 19{,}4$): $\theta \approx 31{,}1 + 30{,}8 \approx 61{,}9^\circ$.

> [!note] Rolul acestor formule
> Atitudinea și căderea din secțiunea următoare sunt reconstruite în vizualizator și nu influențează rezultatele simulării: în nucleu, o dronă doborâtă sau fără legătură pur și simplu nu mai este în viață.

## 3.9 Căderea după pierderea legăturii

Cu $\tau = t - t_{pierd} \ge 0$, $\mathbf{p}_0$ poziția și $\mathbf{v}_0$ viteza la pierdere (diferență centrală cu $h = 0{,}1$ s), $\mathbf{g} = (0, -9{,}81, 0)$:

$$
\mathbf{p}(\tau) = \mathbf{p}_0 + \mathbf{v}_0\, e^{-k\tau}\,\tau + \tfrac{1}{2}(0{,}85\,\mathbf{g})\,\tau^2, \qquad k = 0{,}3 \ \text{s}^{-1}, \quad g_{ef} \approx 8{,}34 \ \text{m/s}^2
$$

Factorul $e^{-k\tau}$ modelează frânarea aerodinamică orizontală; $0{,}85$ reduce gravitația (elicele încetinesc căderea). Impactul: $y \le \mathrm{Ground}(x, z) + 0{,}15$ m.

La croazieră $v_{0y} \approx 0$, deci pe teren plat:

$$
\tau_{imp} = \sqrt{\frac{2h}{g_{ef}}}, \qquad \Delta_h = v_{0h}\,\tau_{imp}\,e^{-k\tau_{imp}}
$$

*Exemplu.* Kamikaze, $h = 45$ m, $v_{0h} = 11{,}3$ m/s: $\tau_{imp} \approx 3{,}3$ s, $\Delta_h \approx 13{,}9$ m. Recon la $300$ m: $\tau_{imp} \approx 8{,}5$ s.

### Limitele formulei empirice

Formula este o **aproximare vizuală**, nu soluția unei ecuații de mișcare. Soluția exactă a frânării liniare $\dot v = -kv$ este

$$
x_{exact}(\tau) = \frac{v_0}{k}\bigl(1 - e^{-k\tau}\bigr) \xrightarrow[\tau \to \infty]{} \frac{v_0}{k}
$$

monotonă. În schimb, $x(\tau) = v_0 \tau e^{-k\tau}$ are derivata $v_0 (1 - k\tau) e^{-k\tau}$, nulă la $\tau = 1/k \approx 3{,}33$ s, cu maximul $v_0 / (ke) \approx 1{,}23\,v_0$. Pentru $\tau > 1/k$ deplasarea orizontală **scade**: la căderi lungi (Recon, $\tau \approx 8{,}5$ s) drona ar „da înapoi”. La kamikaze efectul nu apare, dar impactul cade la $13{,}9$ m față de $23{,}8$ m după soluția exactă.

## 3.10 Sinteză

| Tip | Mișcare | Parametri-cheie | Viteză |
|---|---|---|---|
| Kamikaze | dreaptă + urcare + plonjare | $C \in [38, 55]$, $A = 2$ m, $T = 60$ sau $35$ s | $D/T \approx 8$–$25$ m/s (rezultată) |
| Momeală asalt | ca Kamikaze | $C \in [55, 70]$, $A = 12$ m | rezultată |
| Recon | tranzit + orbită | $R \in \{300, 360, 420\}$, $H \in \{260, 300, 340\}$ | 18 m/s pe orbită |
| Momeală acoperire | orbită ca Recon | $R \in \{250, 290\}$, $H \in \{200, 225\}$ | 20 m/s |
| Releu | dreaptă + hover | AGL 100–170 m, avans 45 s | 15 m/s |
| Logistică | curse dus-întors | 35 m croazieră, 12 m la aruncare | 16 m/s |

## 3.11 Limitări

- Fără vânt, turbulență, baterie, masă sau tracțiune.
- Traiectorii din segmente și arce, fără evitarea obstacolelor în afară de relief.
- Vitezele kamikaze rezultate ($8$–$25$ m/s) sunt modeste față de dronele FPV reale; se pot mări prin scurtarea duratei de tranzit (`StrikeTransit`).
- Căderea folosește o formulă empirică (secțiunea 3.9).
- Bombardierul și interceptorul sunt definite, dar fără plan de zbor în scenariul principal.

Simplificarea este justificată de obiectiv: comparația strategiilor de alocare a canalelor, unde contează *când* și *unde* este drona, nu *cum* se menține în aer.
