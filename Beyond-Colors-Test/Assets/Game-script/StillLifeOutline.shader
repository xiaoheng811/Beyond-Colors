Shader "Beyond Colors/Still Life Outline"
{
    Properties
    {
        [HDR] _Color ("Outline Color", Color) = (1, 0.7, 0.2, 1)
        _Thickness ("Outline Width in Meters", Float) = 0.006
        [PerRendererData] _MeshCenterOS ("Mesh Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ColorWrite ("Color Write Mask", Float) = 15
        [HideInInspector] _StencilCompare ("Stencil Compare", Float) = 6
        [HideInInspector] _StencilPass ("Stencil Pass", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+9" "RenderType"="Transparent" }
        Pass
        {
            Name "Silhouette"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            ColorMask [_ColorWrite]
            Stencil
            {
                Ref 1
                ReadMask 1
                WriteMask 1
                Comp [_StencilCompare]
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Thickness;
                float4 _MeshCenterOS;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                float3 centerWS = TransformObjectToWorld(_MeshCenterOS.xyz);
                float3 radialWS = SafeNormalize(positionWS - centerWS);
                float3 directionWS = SafeNormalize(normalWS + 0.65 * radialWS);
                return TransformWorldToHClip(positionWS + directionWS * _Thickness);
            }

            half4 Frag() : SV_Target
            {
                return _Color;
            }
            ENDHLSL
        }
    }
}
