// Light shafts, warning marks and blob shadows. Drawn without lighting, soft at the edges.
Shader "Brawler/ArenaFade"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Blend ("Destination Blend (1 = add light, 10 = paint over)", Float) = 1
        _Shaft ("Light Shaft", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha [_Blend]
            ColorMask RGB
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Shaft;

            struct v2f
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.view = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 edge = smoothstep(0, 0.3, i.uv) * smoothstep(0, 0.3, 1 - i.uv);
                float facing = abs(dot(normalize(i.normal), normalize(i.view)));
                float shaft = i.uv.y * i.uv.y * facing * facing;
                fixed4 color = _Color;
                color.a *= lerp(edge.x * edge.y, shaft, _Shaft);
                return color;
            }
            ENDCG
        }
    }
    Fallback Off
}
