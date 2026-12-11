# Cyclops Bebop — Optic Blast Mod (Deadlock)

Mod cosmético client-side para **Bebop** en **Deadlock** (Source 2) inspirado en **Cíclope (Cyclops)** de los X-Men.

## Características

1. **Láser desde los ojos (Disparo principal + Ultimate):**
   - Mueve los attachments `muzzle_flash`, `muzzle_fx` y `muzzle_static_fx` de `models/heroes_staging/bebop/bebop.vmdl_c` desde el cañón del brazo al hueso `head` en la posición frontal del visor/ojo (`offset = [2.2, 6.5, 0.0]`).
2. **Animaciones personalizadas estilo Cíclope (v1.1 — 59 clips compilados):**
   - **Pose de mano en el visor (43 clips):** al estar en combate, correr, apuntar (ADS), agacharse, saltar, estar en el aire, hacer air-dash o deslizarse, Bebop lleva la mano derecha con los dedos hacia su visor como Cíclope (manteniendo su mano con dedos en lugar de transformarla en cañón).
   - **Ultimate con brazo descansando (16 clips):** conserva la caminata/postura pesada original del Hyper Beam en el suelo, pero con el brazo derecho descansando relajado al costado (sin apuntar con el arma).
3. **Ultimate (Hyper Beam) rojo rubí:**
   - Recolorea **36 sistemas de partículas** (`particles/abilities/bebop/bebop_laser_beam*.vpcf_c`) y **4 materiales** (`bebop_laser*.vmat_c`) de morado/violeta a **rojo rubí intenso**, manteniendo el núcleo incandescente.
4. **Láser primario y destello del visor unificados:**
   - Ajusta **7 sistemas de partículas** en `particles/weapon_fx/bebop/` para un rojo rubí uniforme.
5. **Versión opcional con música en la Ultimate (`CaliforniaUlt`):**
   - Reproduce la canción desde el minuto `0:36` durante toda la Ultimate (30 s en `PCM16 44.1 kHz` estéreo, reemplazando los 8 slots `bebop_a4_hyperbeam_lp_01..08.vsnd_c`).
   - Incluye `volume_fade_out = 2.0` s en `soundevents/hero/bebop.vsndevts_c` para que la música se desvanezca gradualmente al terminar o cancelar la ulti.

## Versiones (Descargas en Releases)

Descarga **solo una** de las dos versiones desde la sección [Releases](https://github.com/deadlock-mods/cyclops-bebop/releases):

- **`Cyclops_Bebop_OpticBlast.zip`**: Solo visual (láser desde los ojos + ulti roja + 59 animaciones personalizadas).
- **`Cyclops_Bebop_OpticBlast_CaliforniaUlt.zip`**: Todo lo visual + música en la Ultimate con fade-out gradual.

## Instalación

### Opción A — Deadlock Mod Manager (Recomendado)
1. Descarga el `.zip` de la versión que prefieras desde **Releases**.
2. Impórtalo en **Deadlock Mod Manager** y actívalo.

### Opción B — Manual
1. Extrae `pak99_dir.vpk` del `.zip`.
2. Cópialo en `C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\addons\`.

## Compilar desde cero

Requiere **.NET 10 SDK** y una instalación local de Deadlock (los 59 clips `.vnmclip_c` ya compilados se incluyen en `custom_clips/`):

```powershell
# 1. Compilar versión visual (bebop.vmdl_c + partículas + materiales + animaciones -> output/pak99_dir.vpk & .zip)
dotnet run --project Builder/Builder.csproj

# 2. Compilar versión con audio en la ulti (requiere california_036_pcm16.raw + output/pak99_dir.vpk)
dotnet run --project AudioTools/AudioTools.csproj
```
