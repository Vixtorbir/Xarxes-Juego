// A soft dark spot on the floor under an object, so it sits on the ground. The texture's alpha is
// the shape. No LightMode tag, so it works in the Built-in Render Pipeline and in URP
Shader "XJO/BlobShadow"
{
    Properties
    {
        _MainTex ("Shape", 2D) = "white" {}
        _Strength ("Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Strength;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(0.08, 0.1, 0.06, tex2D(_MainTex, i.uv).a * _Strength);
            }
            ENDCG
        }
    }
}
