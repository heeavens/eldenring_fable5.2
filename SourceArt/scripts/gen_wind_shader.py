"""Derives Ashfall/LitWind from the installed HDRP Lit shader by swapping in a wind-aware data include.
Re-run after an HDRP upgrade so the copy tracks the package version."""
import glob, re, os
ROOT = "/Users/admin/Downloads/elden_fable/elden_fable"
pkg = glob.glob(ROOT + "/Library/PackageCache/com.unity.render-pipelines.high-definition@*/Runtime/Material/Lit/Lit.shader")[0]
src = open(pkg).read()
src = src.replace('Shader "HDRP/Lit"', 'Shader "Ashfall/LitWind"', 1)
props = '''        // Wind (Ashfall)
        _WindBase("Wind Base Height", Float) = 0.0
        _WindHeight("Wind Height", Float) = 1.0
        _WindAmount("Wind Amount", Float) = 1.0
        _WindFlutter("Wind Flutter", Float) = 0.0
        _WindInteract("Wind Interaction", Float) = 1.0

'''
i = src.index("Properties") 
i = src.index("{", i) + 1
src = src[:i] + "\n" + props + src[i:]
n = src.count('#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"')
src = src.replace('#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"',
                  '#include "Assets/Shaders/LitWindData.hlsl"')
# The wind uniforms are not DOTS-instanced, so keep this shader out of the GPU Resident Drawer path.
src = "\n".join(l for l in src.split("\n") if "DOTS_INSTANCING_ON" not in l)
open(ROOT + "/Assets/Shaders/LitWind.shader", "w").write(src)
print("LitWind.shader written,", n, "includes replaced")
