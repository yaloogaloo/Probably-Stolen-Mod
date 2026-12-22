# foil_v2 CHANNELS

Seed: `20261220`
Size: `2048x2048`
Card aspect (W/H): `0.693069` (= 140/202)

## foil_v2_diag_pack.png (Rank 5)

{
  "kind": "diag_45",
  "period_physical": 0.019622378740881498,
  "ridge_sharpness": 5.5,
  "tangent_physical": "(-1/sqrt2, +1/sqrt2) = 45\u00b0 ridge axis",
  "channels": {
    "R": "ridge_height 0..1",
    "G": "tangent_x_phys encoded 0.5+0.5*x",
    "B": "tangent_y_phys encoded 0.5+0.5*y",
    "A": "roughness 0..1 (higher=broader lobe)"
  }
}

Analysis: {
  "seam_h_mse": 24.89794921875,
  "seam_v_mse": 41.09765625,
  "height_mean": 0.12063761411928663,
  "height_std": 0.19268913955685227,
  "height_min": 0.0,
  "height_max": 0.9529411764705882,
  "dominant_normal_deg_phys": -70.5328552049437,
  "expected_normal_deg": 45.0,
  "normal_error_deg": 25.5328552049437,
  "tangent_mean_angle_deg": 135.0,
  "expected_tangent_deg": 135.0,
  "alpha_mean": 114.17119550704956,
  "alpha_min": 59,
  "alpha_max": 173
}

## foil_v2_ortho_pack.png (Rank 6/7)

{
  "kind": "ortho_0_90",
  "period_physical": 0.026,
  "ridge_sharpness": 5.5,
  "R": "0\u00b0 ridge height (horizontal lines / tangent=(1,0))",
  "G": "90\u00b0 ridge height (vertical lines / tangent=(0,1))",
  "B": "combined peak",
  "A": "roughness"
}

Analysis: {
  "seam_h_mse": 0.7451171875,
  "seam_v_mse": 0.53955078125,
  "H_mean": 0.11997924692490522,
  "V_mean": 0.11958123655880198,
  "H_normal_deg": -14.154612964396101,
  "V_normal_deg": 9.599381644681753,
  "H_normal_err_from_90": 14.154612964396101,
  "V_normal_err_from_0": 9.599381644681753,
  "alpha_mean": 106.55283737182617,
  "alpha_min": 60,
  "alpha_max": 165
}

## Screen spacing estimates (period ≠ ridge width)

| Context | Card W | Approx ridge period (px) |
|---|---|---|
| Tear | 140 | diag≈5.66 ortho≈5.25 |
| Zoom | 500 | diag≈20.20 ortho≈18.76 |

Ridge **width** is sharper than period (profile power=5.5); expect bright core ~period/4–period/3 px.

## Unity import

- `sRGBTexture: 0` (data)
- MipMap: on, `mipBias: -0.5`, bilinear, aniso 2, wrap repeat, no compression
