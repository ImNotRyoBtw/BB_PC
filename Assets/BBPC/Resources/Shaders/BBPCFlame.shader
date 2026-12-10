// Unlit/Flame del bundle original (data.unity3d/sharedassets8, material "Flame"): traduccion 1:1 del GLSL ES 3.0 (plataforma 9) a Cg.
// Estado del pass (m_ParsedForm): Blend One One, ZWrite Off, ZTest LEqual, Cull Off, Queue Transparent. Usado por IntenseChasingEffect/Frame (temporada RunSeason).
Shader "BBPC/Flame"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _NoiseTex ("Noise", 2D) = "white" {}
        _VoronoiTex ("Voronoi", 2D) = "white" {}
        _MainColor ("Color", Color) = (1,1,1,1)
        _Ramp ("Ramp", Float) = 0
        _StepStart ("Step Start", Float) = 0
        _StepEnd ("Step End", Float) = 1
        _Speed ("Speed", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        LOD 100
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _NoiseTex, _VoronoiTex;
            fixed4 _MainColor; float _Ramp, _StepStart, _StepEnd; float4 _Speed;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float2 n = tex2D(_NoiseTex, _Time.x * _Speed.xy + i.uv).xy;
                float2 uv2 = _Ramp * (n - i.uv) + i.uv;
                float4 c = tex2D(_MainTex, uv2);
                c = saturate((c - _StepStart) * (1.0 / (_StepEnd - _StepStart)));
                c = c * c * (3.0 - 2.0 * c);
                c = c * (i.color * _MainColor);
                float vor = tex2D(_VoronoiTex, _Time.x * _Speed.xy * 0.5 + i.uv).x;
                return c * (n.x * (1.0 - vor)) * i.color.w;
            }
            ENDCG
        }
    }
}
