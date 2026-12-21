Shader "AtlasTests/Standard DoubleSided"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Scale", Float) = 1
        _MetallicGlossMap ("Metallic", 2D) = "white" {}
        _Metallic ("Metallic", Float) = 0
        _Glossiness ("Smoothness", Float) = 0.5
        _GlossMapScale ("Scale", Float) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Strength", Float) = 1
        _EmissionMap ("Emission", 2D) = "white" {}
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        _Cull ("Cull", Float) = 0
    }
    SubShader { Cull [_Cull] Pass { SetTexture [_MainTex] { combine texture } } }
}
