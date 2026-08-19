# Gradient Pearl Demo

This folder is isolated from the existing map baker and runtime code.

1. Open `Scenes/GradientPearlDemo.unity`; the fallback gradient ring is generated immediately in Edit Mode.
2. Select `Gradient Pearl Map` and assign any existing `BakedPearlLevel` to `Baked Level`.
3. Edit gradient presets in `Palettes/DemoGradientPalette.asset`.
4. Tune pearl-like shading in `Materials/GradientPearl.mat`.

The material uses a strong global fill term so the complete gradient stays visible, plus one softer directional light for shallow form shading and soft shadows. It does not use reflections or specular highlights.
