Shader "Unlit/ParticleOutlineUnlitShader"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _OutlineWidth ("Outline Width", Range(0.001, 0.1)) = 0.02
        _OutlineStrength ("Outline Strength", Range(0, 1)) = 0.5 // S값 감소 정도
    }
    
    SubShader
    {
        Tags { "RenderPipeline"="UniversalRenderPipeline" "Queue"="Transparent" "IgnoreProjector"="True" }

        // 아웃라인 Pass (뒷면 렌더링, 더 연한 색 적용)
        Pass
        {
            Name "Outline Pass"
            //Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front // 뒷면만 렌더링

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;   // Vertex Color
                float4 uv         : TEXCOORD0; // 파티클 크기 정보 포함
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _OutlineWidth;
            float _OutlineStrength;
            CBUFFER_END

            // HSV 변환 함수
            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
            }

            float3 HSVtoRGB(float3 hsv)
            {
                float4 K = float4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
                float3 p = abs(frac(hsv.xxx + K.xyz) * 6.0 - K.www);
                return hsv.z * lerp(K.xxx, saturate(p - K.xxx), hsv.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                
                // 파티클 크기 적용
                float adjustedOutline = _OutlineWidth;// * IN.uv.w; // uv.w = 파티클 크기

                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz + normalWS * adjustedOutline);
                OUT.color = IN.color; // Vertex Color 적용
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Vertex Color 반영
                float4 baseColor = IN.color * _BaseColor;
                
                // HSV 변환 후 채도 조절
                float3 baseHSV = RGBtoHSV(baseColor.rgb);
                baseHSV.y *= (1.0 - _OutlineStrength); // Saturation 감소
                float3 outlineColor = HSVtoRGB(baseHSV);
                
                return half4(outlineColor, baseColor.a);
            }
            ENDHLSL
        }

        // 기본 색상 Pass (Vertex Color 적용)
        Pass
        {
            Name "Base Pass"
            Tags { "LightMode"="SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR; // Vertex Color
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.color = IN.color * _BaseColor; // Vertex Color * Base Color 적용
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return IN.color;
            }
            ENDHLSL
        }
    }
}
