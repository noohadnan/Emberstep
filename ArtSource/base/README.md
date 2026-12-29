`hero_head.npz` and `human_body.npz` come from "Body Male - Realistic" by Dan Ulrich, from Blender's Human Base Meshes bundle v1.4.1 (CC0).
Source: https://download.blender.org/demo/asset-bundles/human-base-meshes/

- `hero_head.npz`: made with `extract_base_head.py`; `build_characters.py` restyles it and adds eyes, brows and hair.
- `human_body.npz`: made with `fit_body.py`; the body at 1.80 m with NVIDIA's 77-joint SOMA skeleton fitted inside it (joint names from Kimodo, Apache-2.0).
- `haori.npz`: made with `drape_haori.py`; the coat after settling on that body in Blender's cloth solver.

## Skinned characters (the hero and duelist in the game)

`build_rigged_hero.py` writes `Hero_Rigged.fbx` and `Duelist_Rigged.fbx` to `Assets/Art/Characters/Rigged`, and `Hero_Rigged.blend` here.
`AssembleCourtyard.SwapBodies` puts them in the scene. Both share one skeleton: 77 SOMA joints plus chains for the haori, long sleeve, scarf and belt cords.

## Movement

Every body movement is made once, on this Mac, with NVIDIA Kimodo (SOMA RP v1.2, through the kimodo-mlx port in `../Kimodo`) and saved into
`Assets/Resources/Motion/moves.bytes`. The game only plays that file: no model, network or extra library ships with it.

1. `soma.py` lists the attacks: a sentence, and where the weapon is when the arms are drawn back and when the cut ends. Kimodo gets the hands, chest and head at about ten moments and invents the rest. `TIMING` gives the greatsword its own slower clock. `generate_motion.py` lists everything else by sentence.
2. `../Kimodo/venv/bin/python ArtSource/generate_motion.py ../Kimodo/takes [name ...] --takes 4` (about 5 s a take; existing takes are kept, delete a take to redo it, `--from 4` adds more)
3. `../Kimodo/venv/bin/python ArtSource/bake_motion.py ../Kimodo/takes` fits the takes to the hero, stands him up straight (`TALL` is the lean of each move, `STACK` the upright spine, `KNEES` how much taller he walks), scores them, keeps the best, rebuilds the steps as seamless loops, lays the weapon in the hands and, with `clearance.py`, moves arms and weapons out of the body, measured against its real mesh. It prints what is left (`inside`, `short`). `PICK` in that file overrides the scores.

`Move.Clip` in `Weapons.cs` names the attack each blow plays. `HeroPose.cs` plays the clips on the fight's own timing, eases one into the next, plants the feet and closes the fingers (Kimodo has no finger motion). `ClothChains.cs` moves the cloth: gravity, air drag, no stretch, and contact with legs, back and ground; `TryFeel` holds the settings for each piece.

For a clip outside the game (a trailer, a cutscene), `apply_motion.py` puts one take on `Hero_Rigged.blend` with baked cloth and writes an `.fbx`; `SetupRigged.ClipsOnly` imports those from `Assets/Art/Characters/Rigged/Clips`. It also reads ARDY-SOMA `.npz` and SOMA `.bvh`; Core, G1 and SMPL-X output does not fit.
