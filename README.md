# Drone Swarm Coordinator

Simulator de coordonare a unui roi de drone (joc / proiect de facultate, PATR - Programarea Aplicațiilor în Timp Real), cu vizualizare 3D în Unity.

## Structură

| Folder | Conținut |
|---|---|
| `My project/` | proiectul Unity (2022.3.43f1) |
| `Tools/` | rulare headless (`CoreRunner`), computer vision (`CV`), scripturi Blender |
| `Blend/` | modele 3D |
| `docs/` | documentație tehnică (engleză) |
| `docs_ro/` | referat (română) |

## Cum rulezi

**Jocul** (necesar: Unity 2022.3.43f1, instalat din Unity Hub)
1. `git clone https://github.com/DeadFishEyes2/drone-swarm-coordinator.git`
2. În Unity Hub: *Add project from disk* și alege folderul `My project`.
3. Deschide `Assets/Scenes/SampleScene.unity` și apasă Play.

Prima deschidere durează câteva minute, cât Unity regenerează `Library/`.

**Serverul de computer vision** (opțional; necesar: Python 3.11)
```
pip install -r Tools/CV/requirements.txt
python Tools/CV/cv_server.py
```
Fără el, jocul folosește un detector statistic.

**Simulare headless** (opțional; necesar: .NET 8 SDK)
```
dotnet run --project Tools/CoreRunner
```
