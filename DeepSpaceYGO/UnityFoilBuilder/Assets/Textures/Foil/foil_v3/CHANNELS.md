# foil_v3 CHANNELS

Seed `20261220` size `1024`

## foil_v3_diag_light.png (Rank 5)
- R: short 45° facet reflectance
- GB: preferred tilt (remapped to 0..1 and multiplied by R)
- A: opaque
{
  "rows": 129,
  "frac_gt_0.15": 0.4959096908569336
}

## foil_v3_ortho_light.png (Rank 6/7)
- R: sparse 0° (horizontal) band lightness
- G: sparse 90° (vertical) band lightness
- B: combined + sparkle
- A: combined mask
{
  "freq": 10,
  "H_mean": 0.00875499970880345,
  "V_mean": 0.010283370653893974,
  "frac_combined_gt_0.15": 0.040462493896484375
}

## Semantics
Lightness carriers for Color → ColorDodge. Dark ≈ leave art unchanged.
NOT additive ridge emission (Foil V2).
