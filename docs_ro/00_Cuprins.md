---
tags: [index]
---

# Documentație PATR — Simulator de drone (versiunea în română)

**Programarea Aplicațiilor în Timp Real (PATR)** — proiect de curs.
Sistemul simulează un roi de $N$ drone care își împart $M < N$ canale radio și execută o lovitură sincronizată (*Time-on-Target*) asupra unei poziții întărite, după ce un detector de computer vision a confirmat ținta.

Această documentație este o **refacere în limba română** a documentației din [`docs/`](../docs/README.md), organizată pe capitolele unui referat și centrată pe **logica și calculele simulării**. Tot ce ține de Unity, grafică, interfață și modele 3D este lăsat deliberat deoparte.

> [!info] Cum a fost verificată
> Formulele și parametrii provin din codul nucleului (`My project/Assets/Scripts/Core/`), nu doar din documentația veche. Tabelele cu rezultate din [[12_Experimente_si_rezultate]] au fost **recalculate pe 2026-11-12** cu `CoreRunner` (20 de seminți, detector statistic calibrat). Unde documentația veche se contrazice cu codul sau cu rezultatele, aici se spune explicit.

## Capitolele

| Nr. | Capitol | Despre ce este |
|---|---|---|
| 1 | [[01_Introducere_si_formularea_problemei]] | Problema, ipotezele, scenariul, structura lucrării |
| 2 | [[02_Modelul_simularii]] | Timp discret, determinism, structuri de date, tipurile de drone |
| 3 | [[03_Modelarea_fizica_si_cinematica_dronelor]] | Traiectorii, orbite, atitudine, cădere — formule |
| 4 | [[04_Algoritmi_de_ghidare_si_control]] | Ghidare în buclă deschisă, sosire simultană, planificatoare |
| 5 | [[05_Legatura_radio_si_canalele_de_comunicatie]] | Canale, handover, acoperire radio, relee |
| 6 | [[06_Razboi_electronic_si_bruiaj]] | Ferestre de bruiaj, disponibilitatea canalelor |
| 7 | [[07_Computer_vision_si_recunoastere]] | Cameră, detector, fuziune bayesiană, confirmarea țintei |
| 8 | [[08_Planificarea_resursei_radio]] | Cereri ca sarcini de timp real, cele 5 strategii |
| 9 | [[09_Lovirea_simultana_ToT]] | Time-on-Target, execuția în două etape, determinism |
| 10 | [[10_Stratul_de_lupta]] | Teren, inamic, foc, momeli, aprovizionare, planuri de lovire |
| 11 | [[11_Analiza_schedulabilitatii]] | Utilizare, cerere de procesare, mecanisme de colaps |
| 12 | [[12_Experimente_si_rezultate]] | Metrici, matricea strategie × scenariu, rezultate |
| 13 | [[13_Concluzii_si_directii_viitoare]] | Concluzii, limitări, direcții viitoare |

### Anexe

- [[Anexa_A_Simboluri]] — lista simbolurilor
- [[Anexa_B_Parametri]] — toți parametrii numerici ai modelului
- [[Anexa_C_Pseudocod]] — algoritmii principali în pseudocod
- [[Anexa_D_Reproducerea_rezultatelor]] — cum se rulează experimentele

## Corespondența cu documentația engleză

| Capitol nou | Surse din `docs/` | Sursă în cod |
|---|---|---|
| 1 | `README.md`, `scenarios/mission_timeline_tot.md` | `Scenarios.cs` |
| 2 | `architecture/dual_execution_model.md`, `scenarios/scenario_generation.md` | `Types.cs`, `Simulation.cs` |
| 3 | `drones/flight_dynamics.md`, `drones/model_specifications.md` | `Battle.cs` (`DronePlan`), `Recon.cs` (`ReconOrbit`) |
| 4 | `drones/flight_dynamics.md`, `code_reference/battle.md` | `Battle.cs` (planificatoare) |
| 5 | `architecture/communication_channels.md`, `drones/avionics_and_sensors.md` | `Simulation.cs`, `Battle.cs` (`UpdateLinks`) |
| 6 | `scenarios/jamming_and_interference.md` | `Types.cs` (`JamWindow`) |
| 7 | `reconnaissance_cv/*` | `Recon.cs`, `Tools/CV/` |
| 8 | `strategies/scheduling_analysis.md` | `Strategies.cs` |
| 9 | `scenarios/mission_timeline_tot.md` | `Missions.cs` |
| 10 | `code_reference/battle.md` | `Battle.cs`, `Battlefield.cs`, `Terrain.cs` |
| 11 | `strategies/formal_realtime_proofs.md`, `strategies/overload_and_starvation.md` | — |
| 12 | `strategies/comparative_metrics.md` | `Metrics.cs`, `Experiment.cs` |

### Lăsat în afara acestei versiuni

Documentele despre `environment_and_ui/` (interfață, grafică, hartă tactică), `drones/visual_and_blender_rigs.md` și `drones/blender_procedural_generation.md` descriu vizualizarea 3D în Unity și modelele Blender. Nu conțin calcule ale simulării și nu au fost duplicate. Rămân disponibile în varianta engleză.

## Convenții

- Unități SI: metri, secunde, radiani sau grade (precizat). Timpul este timp simulat, nu timp de ceas.
- Sistem de coordonate: $x$ est, $z$ nord, $y$ în sus; stația de control (GCS) în origine, ținta în $(0,\,700)$ m.
- Virgula zecimală, ca în română; în formule se scrie `0{,}86`.
- „Canal-secundă” = o secundă de transmisie pe un canal.
