Shader "Hidden/UnityTools/AtlasBake"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _MetallicGlossMap ("Metallic", 2D) = "white" {}
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _EmissionMap ("Emission", 2D) = "white" {}
        _SpecGlossMap ("Roughness", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "UnityStandardUtils.cginc"
            sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap, _EmissionMap;
            float4 _Area, _Tint, _Glow, _Flags, _Values, _Sampling;
            sampler2D _SpecGlossMap;
            int _Map, _Channel, _Autodesk;

            float4 frag(v2f_img i) : SV_Target
            {
                float2 size = _Area.xy;
                // Continue into padding so each sampler applies its own wrap mode.
                float2 uv = (i.uv * _Area.zw - (_Area.zw - size) * .5) / size;
                uv = uv * _Sampling.xy + _Sampling.zw;
                float4 albedo = tex2D(_MainTex, uv);
                float4 c = albedo * _Tint;
                if (_Flags.x) c.a = _Tint.a;
                if (_Map == 1)
                {
                    float3 n = float3(0,0,1);
                    if (_Flags.y) n = UnpackScaleNormal(tex2D(_BumpMap,uv), _Values.x);
                    c = float4(normalize(n) * .5 + .5, 1);
                }
                if (_Map == 2)
                {
                    float4 metal = tex2D(_MetallicGlossMap,uv);
                    float gloss = _Flags.x ? albedo.a : (_Flags.z ? metal.a : 1);
                    c = float4(_Flags.z ? metal.r : _Values.y,0,0,_Autodesk ? 1 : gloss * _Values.z);
                }
                if (_Map == 3)
                {
                    float ao = lerp(1,tex2D(_OcclusionMap,uv).g,_Values.w);
                    c = float4(ao,ao,ao,1);
                }
                if (_Map == 4) c = float4(tex2D(_EmissionMap,uv).rgb * _Glow.rgb,1);
                if (_Map == 5)
                {
                    float rough = _Flags.w ? tex2D(_SpecGlossMap,uv).r : _Values.z;
                    c = float4(rough,rough,rough,1);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                if (_Map == 0) c.rgb = LinearToGammaSpace(c.rgb);
                #endif
                if (_Channel > 0) c = float4(c[_Channel-1].xxx,1);
                return c;
            }
            ENDCG
        }
    }
}
