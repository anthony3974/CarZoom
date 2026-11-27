# VISUAL_TARGET.md

Night traffic-dodging arcade racer, Unity URP, PC + Android.
Source: 19 screenshots (2576×1449), all from Assetto Corsa videos (titles visible in the YouTube player UI in images 8–13 and 19).

## Read this first

- **No image shows a sunset.** There is no sun, no dusk sky, and no daylight except a sodium-lit tunnel (image 1). Everything about "sun position" and "sunset gradient" is **not in the references**. Sections 1 and 2 describe night only. Get sunset references before building a sunset variant.
- **The images contain three different looks.** They are specced together below, with per-look differences marked.
  - **Look A (images 1–8):** Audi RS5 cockpit. Warm sodium-yellow environment, magenta/purple interior ambient, high contrast.
  - **Look B (images 9–13):** Porsche (crest visible, model unconfirmed). Very dark, wet road, warm-brown, desaturated.
  - **Look C (images 14–19):** Lamborghini-style car ("Performante" script on fender in image 16). Teal/green-black grade, about 2.35:1 letterbox, only red saturated.
- Pick one look as the primary target. A and C are the most distinct. B is mostly "A with wet road and less light".
- Screenshots are video-compressed. Dark areas show blocking. Hex values are eyeballed. Clearcoat flake, grain and chromatic aberration are too fine to judge.
- Tags: **[seen]** clearly visible, **[likely]** consistent with what is visible, **[unsure]** ambiguous.
- YouTube UI (title, progress bar, buttons) and the small corner icon in images 1–8 are not part of the game visuals.

## Per-image summary

| # | File (suffix) | One-line summary |
|---|---|---|
| 1 | …726 | RS5 cockpit in a yellow-lit tunnel; magenta ambient and purple fibre-optic headliner; gloved hands; red and blue cars ahead; droplets on side glass. |
| 2 | …715 | Night highway, RS5; red car passing very close on the right as a smeared red taillight streak; lamp halo and lit office windows left. |
| 3 | …712 | White car passing on the right, heavily motion-smeared; red and white cars ahead; warm lamp halo top-centre; air freshener hanging from mirror. |
| 4 | …708 | Elevated road, lit office block left; blue truck-like vehicle and dark car ahead; red tail-light streak from passing car on the right. |
| 5 | …703 | Elevated road past a lit parking structure; red, green and blue cars ahead; 4-digit number on top of steering wheel. |
| 6 | …699 | White box truck blurred in the left lane, white car ahead, overhead gantry sign, lamp halo; side mirror shows lit road behind. |
| 7 | …696 | Under a curved concrete flyover lit yellow-olive; blurred yellow-orange vehicle at left; heavy droplets on left glass; red car ahead. |
| 8 | …694 | Player UI "Kerosene (POV)", 0:38/1:31. Same RS5; white and blue cars ahead; rows of lamps converging. |
| 9 | …623 | Porsche cockpit, "Sad Voicemail" 4:31. Very dark wet road, double yellow line, wipers visible, white gloves, analog gauges plus Android-style screen. |
| 10 | …594 | Same Porsche, 2:08, under a flyover; amber lamp; orange smears on wet road; mirrors wash red. |
| 11 | …580 | Exterior cinematic cam, 1:49. Dark car angled toward camera, headlights on, spray behind it, lit building left, cable-stay pylon behind. |
| 12 | …574 | Porsche, 1:15; green overhead signs, lit office windows, red mirror wash, wipers. |
| 13 | …568 | Porsche, 0:45; red car ahead, orange reflections on wet asphalt, red mirrors, very dark. |
| 14 | …510 | Letterboxed Lambo-style cockpit, gear 5, 181 km/h; blue sedan and red car ahead on a bridge; green-lit pylon; teal grade. |
| 15 | …501 | Same, gear 4, 160 km/h; yellow and red cars ahead; lamp rows converge on green pylon. |
| 16 | …470 | Wheel-level exterior cam; pale body with "Performante" script; pitted/bumpy surface texture; road streaking; lamps in distance. |
| 17 | …460 | Gear 5, 202 km/h; white A-frame concrete pylons ahead; red sedan and white car ahead; red car smeared on right; side mirror shows a bright white shape. |
| 18 | …458 | Gear 5, 187 km/h; same bridge, red cars ahead, bright white shape in side mirror. |
| 19 | …449 | Player UI "Hey...are you ok?", 0:06/1:49; gear 6, 157 km/h; green-lit pylon; yellow and red cars ahead. |

---

## Combined spec

### 1. Overall mood and time of day

- **Time:** deep night. No sun or moon visible [seen]. Scene is mostly near-black with sparse hot light sources.
- **Sky:** essentially black.
  - Zenith ≈ `#030306`.
  - A very faint warm lift near the horizon, ≈ `#140E0A` (Look A, [unsure], under ~5% luminance).
  - Look C reads green-black: zenith ≈ `#030605`, horizon ≈ `#08100D`.
  - No readable gradient beyond that.
- **Stars:** small bright specks on the glass in A. In image 7 they are clearly droplets with dark rims. **Most likely droplets on glass, not stars** [unsure]. Do not build a star sky from this.
- **Haze/fog:** none visible in A and C beyond bloom halos. B has a light low haze and spray near the horizon (images 9, 11) [likely].
- **Darkness:** about 60–70% of every frame is under ~5% luminance. Information lives in the lights, not in the unlit surfaces.
- **Dominant tint by look:**
  - A: warm sodium yellow on the environment plus magenta in the interior.
  - B: warm brown-amber.
  - C: teal-green.

### 2. Lighting

- **Key light:** none in the sense of sun/moon. Light comes from overhead street lamps, the player car's headlights, traffic lights, and the car's own interior LEDs.
- **Rim light:** none visible.
- **Cast shadows:** none visible under lamps [unsure]. Light reads soft and ambient.
- **Street lamps:**
  - White-hot core `#FFFFFF`.
  - Look A halo: warm yellow `#E8C878` fading to `#3A2E18`. Halo radius ≈ 4–6% of screen width for a lamp in the upper-mid frame [seen, images 3, 6, 8].
  - Look B/C lamps in some shots read cooler or whiter (image 11 twin-arm lamps are cool white ≈ `#EAF4FF`; images 9, 10 are amber ≈ `#FFC060`). Both types exist.
  - Lamps repeat down the road in converging rows, from single poles to twin-arm heads. Rows of small yellow-orange points mark distance.
- **Light pools on road:** soft lit patches under lamps. Road brightens from ≈ `#2B2724` to ≈ `#5A5248` (A), or from ≈ `#1F2723` to ≈ `#3E4A44` (C).
- **Headlights (player):**
  - A soft pale pool on the road ahead, roughly 30–50 m, in images 14, 15 [seen]. No visible volumetric beam.
  - Other cars' headlights are cool white.
  - On wet road (image 11) the lamps produce two bright elongated white streaks on the asphalt.
- **Taillights:**
  - Saturated red, core ≈ `#FF3B30` bleeding to `#FF1A1A`, usually horizontal LED bars (images 2, 4, 14, 17).
  - Bloom scales with apparent size and closeness. The passing car in image 2 has a glow roughly 20% of screen width. Distant cars have tiny dots.
  - Red light spills onto the road surface around close cars [likely].
- **Interior ambient (Look A only):**
  - Magenta/purple LED strips on dash edge, door and footwell.
  - Glow ≈ `#C026D3`, strip highlights ≈ `#E9A6FF`.
  - Glow spills onto the base of the windshield.
  - Fibre-optic star headliner: small `#C44DFF` points, sparse.
  - Steering-wheel top has a row of small blue LEDs `#3DA0FF` plus a small number readout.
- **Bloom:** strong, soft, wide. Highlights clip to white and wrap in tinted halo. This is the biggest light-quality signal in the references.
- **Lens flare:** no streaks, ghosts or anamorphic flare visible [seen]. Glow only.

### 3. Road

- **Asphalt:**
  - A: dark warm grey, base ≈ `#2B2724`.
  - B: darker, ≈ `#151412`.
  - C: teal-grey, ≈ `#1F2723`.
  - Tunnel (image 1): lit warm grey ≈ `#8E8672`.
- **Wetness/gloss:**
  - **B is clearly wet.** Rain on windshield, wipers on, orange/amber lamp smears on the road, spray behind the car (images 9–13).
  - **A is damp-looking at most.** Droplets on glass, slight sheen under red taillights, mostly matte [unsure].
  - **C looks mostly dry with a mild sheen** [unsure].
- **What reflects in the road (B):** lamps as vertical stretched smears, headlights as bright streaks (image 11), taillight red. Reflections are soft, not mirror-sharp.
- **Lane markings:**
  - Short white dashes with long gaps, bright (A and C).
  - Solid white edge lines.
  - Double solid yellow centre line in B, ≈ `#C9A21E`.
  - Markings catch light and read brighter than the asphalt. No visible wear detail.
- **Edges:**
  - Tall continuous concrete or pale parapet barriers on both sides, ≈ `#8C897C` under lamps (images 5, 6, 8, 14).
  - White guardrail posts with red reflectors in B (image 9).
  - Left-edge barrier shows multiple parallel horizontal lines (image 16).
- **Surface detail:** dark patches/smears on the road in image 7 [unsure what they are].

### 4. Car paint and materials

- **Traffic paint:**
  - Glossy, saturated, with broad soft highlights. Red ≈ `#C21A22`, blue and white common.
  - A thin sharp lamp-streak highlight along the fender top (image 16) [seen]. This suggests clearcoat-style specular.
  - Flake: not resolvable [unsure].
- **Player car body (image 16):** pale body with a bumpy, pitted surface texture. Could be dirt/water beading or a heavy normal map [unsure]. Do not copy without confirming.
- **Glass:**
  - Clear, no visible tint.
  - Sparse small droplets (≈ 3–8 px) on side glass and the windshield edge, with bright lamp specks. Windshield wipers visible in B.
- **Tires/wheels:** only seen in image 16. Dark wheel face, black tire, no highlights, wheel arch black, no spoke detail readable.
- **Brake/taillight glow:** red emissive bars with bloom, see section 2.
- **Interior (cockpit shots):**
  - Carbon-twill trim on dash and door (image 1).
  - Suede-like wheel rim, driving gloves.
  - Digital cluster glowing red/white.
  - Dashcam box, air freshener hanging from mirror ("BLACK ICE"), Android-style infotainment screen on dash.
  - These are optional props.

### 5. Reflections

- **Mirrors are live renders** of the scene behind (cars, lamps, road, lit buildings) in A, B and C [seen]. They are not static cubemaps. Quality is low-res and dark.
- **Side mirror in C (images 17, 18, 19):** bright white shape inside [unsure: could be the car's own body or mirror cap].
- **B mirrors (images 9, 10, 12, 13):** flat red/orange wash. Cause unclear (tinted glass or a render quirk). Not a target until confirmed.
- **Road:** reflects lamps (stretched vertically), headlights, taillight red. Soft.
- **Paint:** reflects lamp highlights as thin streaks [seen]. Nothing sky-like is visible in any reflection.
- **Windshield:** no visible dashboard reflection in any shot.

### 6. Camera

- **Primary view:** in-cabin driver's-eye cockpit camera in all POV shots. The player's own car interior is always visible. **No third-person chase camera is in the references.**
- **Height:** driver eye height, behind the wheel, centred. Hood not visible in C. Windshield is a small slot in A.
- **FOV:** very wide. Rearview mirror, both A-pillars and the headliner all fit in frame, with stretched perspective at the edges (image 1). Estimate **> 100° horizontal** [unsure, not measurable from stills].
- **Motion blur:**
  - Strong on passing cars. Cars passing at close range are smeared into a long streak (images 2, 3, 4, 17).
  - Strong on near roadside objects at the edge of frame (left buildings and barrier in image 4, flyover in image 7).
  - Cockpit and distant road stay sharp. This looks like per-object / lateral-periphery blur, not full-screen radial blur [likely].
- **Depth of field:** no obvious DoF [unsure].
- **Vignette:** strong dark corners in C and B [seen]; weaker in A.
- **Letterbox:** images 14–18 are ≈ 2.35:1 with baked black bars [seen]. Not present in A or B.
- **Other exterior cams (only 2 shots):** image 11 is a low cinematic angle ahead of the car, ≈ 10–15 m, ≈ 1 m high [likely]; image 16 is wheel-level beside the car, ≈ 0.5 m. These are cinematic cams, not gameplay cams.
- **Speed effects:** only the lateral smear described above. No visible radial blur, FOV kick or speed lines. Speeds on screen range from 132 to 256 km/h.

### 7. Environment and traffic

- **Roadside:**
  - Lit office buildings with rows of lit windows (images 2–5, 7, 12).
  - A parking structure with horizontal lit slabs (image 5).
  - Pale-green lamp-lit trees (images 2, 8).
  - Curved concrete flyovers with round pillars, lit yellow-olive ≈ `#8A8460` underneath (images 7, 10).
  - Cable-stayed bridge pylons: green-lit in C (≈ `#2FCF6B`), white-grey concrete A-frame in images 17–18.
  - Green overhead gantry signs (images 12, 19).
  - Tunnel with yellow-cream wall panels ≈ `#E4CF86` and a ceiling light line (image 1).
- **Distance fog:** none distinctly visible. Distance is handled by darkness and falling light intensity.
- **Traffic variety:** sedans, hatchbacks, coupes, a white box truck, and a blue truck-like vehicle. Colours: red (most common), blue, white, green, yellow, dark/black.
- **Traffic density:** moderate. About 3–6 cars visible ahead, 2–3 lanes wide, spacing roughly 20–60 m. All visible traffic goes the same direction. Not bumper-to-bumper.

### 8. Post-processing

- **Crushed blacks:** large areas at `#000`–`#050505`.
- **Contrast:** very high. Hot highlights against near-black.
- **A grade:** warm yellow on lit surfaces, saturated magenta and red accents, clipped warm halos.
- **B grade:** low exposure, warm-brown, low saturation.
- **C grade:** teal-green in shadows and midtones, desaturated; red is the only strong colour (taillights, gear digit).
- **Bloom:** see section 2. Heavy.
- **Grain:** not clearly visible; compression noise only [unsure].
- **Chromatic aberration:** not visible [unsure].
- **Lens distortion:** edge stretching in A looks like wide-FOV perspective, maybe plus barrel distortion [unsure].

### 9. HUD

- **No 2D overlay HUD** in any frame. All instrumentation is in-world (diegetic).
- **A:** virtual-cockpit cluster with a track-map shape; wheel-top LED rev lights and a small number.
- **B:** analog speed and rev gauges with a digital speed readout, plus a round info display on the right.
- **C:** low-slung digital cluster: big red gear number, white arc rev bar (white to red), speed bottom-right, small lap/time at bottom-left.
- **Placement:** centred in front of the driver, low in frame.

---

## Mobile feasibility table

| Element | Mobile verdict |
|---|---|
| Near-black night exposure, sparse lights | **Cheap.** Dark ambient colour, unlit/emissive materials. |
| Sky (black, faint horizon lift) | **Cheap.** Solid colour or tiny gradient skybox. No stars needed. |
| Haze / low fog | **Cheap.** URP linear/exp2 fog tinted `#0C1612`–`#140E0A`. |
| Street-lamp halo | **Can be faked.** Additive glow sprites/quads at each lamp, camera-facing, with an HDR bloom pass only if cheap. |
| Taillight glow and bloom | **Can be faked.** Emissive bar mesh plus additive glow quad scaled by distance. Skip real lights. |
| Headlight pool on road | **Can be faked.** Additive soft-edged decal/quad on the road ahead of the car. No real spot lights (URP mobile per-object light limits). |
| Light pools under lamps | **Can be faked.** Baked into road texture or additive decals. |
| Interior magenta ambient (A) | **Cheap.** Emissive materials and a few baked glow strips. |
| Fibre-optic star headliner (A) | **Cheap.** Emissive point texture. |
| Lens flare | **Cheap.** Not seen in refs; do not implement. |
| HDR bloom (soft, wide, heavy) | **PC only** at full quality. On mobile use the **can-be-faked** version above, or one half-res bloom with a single downsample. |
| Asphalt base colour | **Cheap.** Texture/vertex colour. |
| Wet gloss with stretched lamp reflections | **Can be faked.** Smoothness map plus Fresnel; pre-baked streak textures or vertical additive streak quads under lamps and taillights. Full planar/screen-space reflections are PC only (URP has no built-in SSR that I know of; verify for your Unity version). |
| Lane markings (dashes, solid, double yellow) | **Cheap.** Texture/decals, slightly emissive for sheen. |
| Concrete barriers and edge details | **Cheap.** Baked/low-poly. |
| Road smears/dark patches | **Cheap.** Decal texture. |
| Car clearcoat paint | **Can be faked.** Cubemap + Fresnel + one sharp highlight streak texture; no real-time reflection probes. |
| Body dirt / pitted texture | **Cheap.** Normal map. Only if confirmed as target. |
| Glass tint / droplets on glass | **Can be faked.** Screen-space or glass-quad overlay with a few animated droplet sprites. |
| Tires and wheels | **Cheap.** Dark matte materials. |
| Brake-light emissive | **Cheap.** Emissive material plus glow sprite. |
| Rearview and side mirrors (live render) | **PC only** at full res. **Can be faked** on mobile: 128–256 px render texture at 15–30 fps, or a static dark panel with instanced tail-light dots. |
| Road reflections (lamps, headlights, taillights) | **Can be faked.** See wet gloss row. |
| Paint reflections of lamps | **Can be faked.** Same cubemap + streak highlight. |
| Cockpit camera, driver eye height | **Cheap.** |
| Wide FOV (> 100°) | **Cheap.** Raise FOV; watch edge stretching and overdraw. |
| Per-object / camera motion blur | **PC only** as a real post effect. **Can be faked** on mobile: velocity-stretched quads or additive streaks on passing cars, shader streak on near barriers/flyovers, a cheap edge-only blur. |
| Depth of field | **Cheap.** Not seen; skip. |
| Vignette | **Cheap.** UI overlay texture. |
| Letterbox bars (C) | **Cheap.** UI bars. |
| Speed effects | **Cheap.** None visible in refs; lateral blur only. |
| Lit buildings, lit windows | **Cheap.** Emissive atlas, baked; static meshes with simple unlit shader. |
| Flyovers, pylons, gantry signs, tunnel | **Cheap.** Static meshes, baked lighting, small texture sets. |
| Trees, roadside greenery | **Cheap.** Simple cards, baked lit colour. |
| Distance fog | **Cheap.** See haze row. |
| Traffic variety and density | **Cheap** with GPU instancing, LODs, and about 6–8 visible cars. |
| Colour grade (A, B, C) | **Cheap.** One LUT via URP colour lookup, or grade baked into materials. |
| Crushed blacks / high contrast | **Cheap.** Part of the LUT. |
| Film grain | **Cheap.** Not clearly seen; skip or use a subtle overlay texture. |
| Chromatic aberration | **Cheap.** Not seen; skip. |
| Rain/spray particles (B) | **Can be faked.** A few alpha-tested particles; watch overdraw. |
| Diegetic cluster (digital or analog) | **Cheap.** Shader/canvas texture on the dash, updated sparingly. No render-to-texture. |

---

## Priorities

### Top 5 contributors to the look (protect first)

1. **Hot, wide bloom on lamps and taillights.** Halos and the red glow of nearby cars are the most identifiable feature.
2. **Very dark exposure with sparse light points.** Black space around lights is what makes them read.
3. **Per-look colour grade with crushed blacks and vignette.** Warm yellow with magenta (A) or teal-green with only red saturated (C).
4. **Lateral motion smear on passing traffic and near roadside objects.** This provides most of the speed feel while the cockpit stays sharp.
5. **Road sheen with stretched lamp and taillight reflections.** Clearest in B, subtle in A and C.

### Top 5 most expensive to render (cut first)

Ranking is my engineering estimate for URP on Android, not something visible in the images.

1. **Live-render mirrors** (rear-view plus both sides). Extra scene render each frame.
2. **Full-screen per-object/camera motion blur.**
3. **Real-time wet-road reflections** (planar or screen-space) and dynamic reflection probes on cars.
4. **High-quality HDR bloom** at full res with multiple passes, combined with a heavy post stack.
5. **Rain droplets and spray particles** over glass and road. They cost mostly through transparent overdraw.

## Gaps in the references

- No sunset or dusk imagery. No daylight except one tunnel.
- No third-person gameplay camera. Only cockpit POV and two cinematic exterior cams.
- No 2D overlay HUD. If the game needs speed, score or lane UI, it is not specified here.
- Nothing readable on paint flake, grain, chromatic aberration, or DoF.
- Rendering technique is not visible, e.g. whether lamps are real lights or emissive plus bloom. The spec assumes emissive plus bloom.
