// A color, and an optional texture, lit by a fixed warm sun and a sky above and the ground below.
// It has no LightMode tag and does not use the pipeline's lights, so it looks the same in the
// Built-in Render Pipeline and in URP
Shader "XJO/SimpleLit"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Texture", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            sampler2D _MainTex;
            float4 _MainTex_ST;

            static const float3 SunDirection = float3(0.45, 1.0, -0.35);
            static const float3 SunColor = float3(0.62, 0.56, 0.46);
            static const float3 SkyColor = float3(0.62, 0.66, 0.72);
            static const float3 GroundColor = float3(0.40, 0.38, 0.34);

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 normal = normalize(i.normal);
                float sun = saturate(dot(normal, normalize(SunDirection)));
                float3 ambient = lerp(GroundColor, SkyColor, normal.y * 0.5 + 0.5);
                fixed3 color = _Color.rgb * tex2D(_MainTex, i.uv).rgb;
                return fixed4(color * (ambient + SunColor * sun), 1.0);
            }
            ENDCG
        }
    }
}
