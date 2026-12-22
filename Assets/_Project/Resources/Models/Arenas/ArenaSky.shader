// Painted sky: three colours, a glow around the sun, soft cloud bands and a few big stars.
Shader "Brawler/ArenaSky"
{
    Properties
    {
        _Top ("Top", Color) = (0.2, 0.25, 0.5, 1)
        _Horizon ("Horizon", Color) = (1, 0.6, 0.4, 1)
        _Bottom ("Bottom", Color) = (0.4, 0.3, 0.5, 1)
        _SunColor ("Sun", Color) = (1, 0.8, 0.6, 1)
        _SunDirection ("Direction to the Sun", Vector) = (0, 0.5, 1, 0)
        _Clouds ("Clouds", Range(0, 1)) = 0.5
        _Stars ("Stars", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Top, _Horizon, _Bottom, _SunColor, _SunDirection;
            float _Clouds, _Stars;

            struct v2f
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.position = UnityObjectToClipPos(vertex);
                o.direction = vertex.xyz;
                return o;
            }

            float hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float up = saturate(d.y), down = saturate(-d.y);
                float3 color = lerp(_Horizon.rgb, _Top.rgb, pow(smoothstep(0, 0.75, up), 0.7));
                color = lerp(color, _Bottom.rgb, smoothstep(0, 0.35, down));

                float sun = saturate(dot(d, normalize(_SunDirection.xyz)));
                color += _SunColor.rgb * (0.35 * pow(sun, 6) + 0.6 * smoothstep(0.9965, 0.998, sun));

                // Long flat bands, thicker near the horizon.
                float turn = atan2(d.x, d.z);
                float wave = sin(turn * 3 + d.y * 9) * 0.5 + sin(turn * 7 - d.y * 23 + 1.7) * 0.3 + sin(turn * 13 + 4.1) * 0.2;
                float band = smoothstep(0.12, 0.34, wave * 0.5 + sin(d.y * 34 + wave * 2) * 0.28) * smoothstep(0.02, 0.12, d.y) * smoothstep(0.62, 0.2, d.y);
                color = lerp(color, lerp(_Horizon.rgb, _SunColor.rgb, 0.45), band * 0.45 * _Clouds);

                float2 grid = float2(turn * 14, d.y * 22), cell = floor(grid);
                float2 spot = frac(grid) - 0.5 - 0.6 * (float2(hash(cell), hash(cell + 7.7)) - 0.5);
                float star = smoothstep(0.09, 0.02, length(spot)) * step(0.72, hash(cell + 3.1));
                color += star * _Stars * smoothstep(0.15, 0.5, d.y);
                return float4(color, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
