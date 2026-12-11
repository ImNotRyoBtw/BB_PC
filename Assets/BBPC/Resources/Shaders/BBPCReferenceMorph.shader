// EX20261012/ReferenceMorph del bundle original (cover de la ruleta EX Void Matt, android_voidMatt_cover_e505c3e7ce, Shader pathid 4671205353266300622):
// traduccion 1:1 del GLSL ES 3.0 (SubProgram gles3 hw_tier00) a Cg. Estado del pass (m_ParsedForm): Blend SrcAlpha OneMinusSrcAlpha (alpha igual), ZWrite Off, ZTest LEqual, Cull Off, Queue Transparent.
// _EXUseTestTime/_EXTestTime (globals de pruebas del autor, no definidos en juego = 0) -> se usa _Time.y.
Shader "BBPC/EXReferenceMorph"
{
    Properties
    {
        _MainTex ("Original reference frames", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Hue ("Hue shift", Float) = 0.0
        _Frames ("Frames, FPS, columns, rows", Vector) = (8,10,4,2)
        _Cell ("Cell stride XY, image size XY", Vector) = (0.25,0.5,0.25,0.5)
        _Pad ("Image offset within cell", Vector) = (0,0,0,0)
        _SourceRect ("Source UV min XY / size XY", Vector) = (0,0,1,1)
        _DarkCutoff ("Reference noise cutoff", Float) = 0.0
        _IsAtlas ("Atlas enabled", Float) = 1.0
        _ForceFrame ("Preview frame override; -1 uses time", Float) = -1.0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Color, _Frames, _Cell, _Pad, _SourceRect;
            float _Hue, _DarkCutoff, _IsAtlas, _ForceFrame;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color * _Color; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float2 r = (i.uv - _SourceRect.xy) / _SourceRect.zw;
                float edge = min(min(1.0 - r.y, 1.0 - r.x), min(r.y, r.x));
                bool atlas = 0.5 < _IsAtlas;
                if (atlas && edge < 0.0) discard;
                float t = max(_Time.y, 0.0);
                float f = floor(t * _Frames.y + 9.99999975e-05) / _Frames.x;
                float fr = frac(abs(f));
                f = (f >= -f) ? fr : -fr;
                f = f * _Frames.x;
                f = (_ForceFrame >= 0.0) ? _ForceFrame : f;
                float c = f / _Frames.z;
                float2 cell;
                cell.y = floor(c);
                float cr = frac(abs(c));
                c = (c >= -c) ? cr : -cr;
                cell.x = c * _Frames.z;
                float2 uv = r * _Cell.zw + (cell * _Cell.xy + _Pad.xy);
                uv = atlas ? uv : i.uv;
                float4 col = tex2D(_MainTex, uv);
                if (max(col.x, max(col.y, col.z)) - _DarkCutoff < 0.0) discard;
                const float k = 0.577350259;
                float3 p = col.zxy * k;
                float3 cr3 = col.zxy * k - p.zxy;
                float h = _Hue * 6.28318548;
                float sn = sin(h), cs = cos(h);
                float3 rgb = col.xyz * cs + cr3 * sn;
                float3 outc = dot(float3(k, k, k), col.xyz) * k * (1.0 - cs) + rgb;
                outc = saturate(outc);
                return float4(outc * i.color.xyz, col.w * i.color.w);
            }
            ENDCG
        }
    }
}
