// EX20261012/LocalMeshFlow del bundle original (cover de la ruleta EX Void Matt, Shader pathid -1725673664255919234):
// traduccion 1:1 del GLSL ES 3.0 (SubProgram gles3 hw_tier00) a Cg. Estado del pass (m_ParsedForm): Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, ZTest LEqual, Cull Off, Queue Transparent.
// _EXUseTestTime/_EXTestTime (globals de pruebas del autor, no definidos en juego = 0) -> se usa _Time.y.
Shader "BBPC/EXLocalMeshFlow"
{
    Properties
    {
        _MainTex ("Single artwork", 2D) = "white" {}
        _SecondTex ("Other half of ring", 2D) = "black" {}
        _Pair ("Combine ring halves", Float) = 0.0
        _Color ("Tint", Color) = (1,1,1,1)
        _Hue ("Hue shift in turns", Float) = 0.0
        _Flow ("UV flow: amplitude, frequency, speed, lower mask", Vector) = (0,20,2,0)
        _Spin ("Rotation: radians per second, center U, center V, ellipse ratio", Vector) = (0,0.5,0.5,1)
        _Pulse ("Light pulse: amount, speed, phase, reserved", Vector) = (0.05,3,0,0)
        _Crop ("Atlas region: min U,V,max U,V", Vector) = (0,0,1,1)
        _DarkCutoff ("Discard reference noise below brightness", Float) = 0.0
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
            sampler2D _MainTex, _SecondTex;
            float4 _Color, _Flow, _Spin, _Pulse, _Crop;
            float _Pair, _Hue, _DarkCutoff;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color * _Color; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float ratio = max(_Spin.w, 0.00999999978);
                float t = _Time.y + _Pulse.z;
                float ang = t * _Spin.x;
                float sa = sin(ang), ca = cos(ang);
                float2 d = i.uv - _Spin.yz;
                float k = d.y * _Spin.w;
                float2 rot = float2(d.x * ca - sa * k, (d.x * sa + ca * k) / ratio);
                float2 p = rot + _Spin.yz;
                float ph = t * _Flow.z;
                float s1 = sin(p.y * _Flow.y - ph) * _Flow.x;
                float m = saturate((p.y - _Flow.w) * 5.55555534);
                m = m * m * (-2.0 * m + 3.0);
                float2 q;
                q.x = s1 * m + p.x;
                float off = sin(q.x * _Flow.y * 0.709999979 - ph * 0.670000017) * _Flow.x;
                q.y = m * off * 0.300000012 + p.y;
                float2 c0 = q - _Crop.xy, c1 = _Crop.zw - q;
                if (min(min(c1.y, c1.x), min(c0.y, c0.x)) < 0.0) discard;
                float4 sec = tex2D(_SecondTex, q);
                float4 mainc = tex2D(_MainTex, q);
                float pulse = _Pulse.x * sin(t * _Pulse.y + q.y * 5.0) + 1.0;
                float pr = saturate(_Pair) * sec.w;
                float inv = 1.0 - mainc.w;
                float3 add = pr * sec.xyz * inv;
                float a2 = pr * inv + mainc.w;
                float4 mixc = float4((mainc.xyz * mainc.w + add) / max(a2, 9.99999975e-06), a2);
                float4 col = (0.0 < _Pair) ? mixc : mainc;
                if (max(col.x, max(col.y, col.z)) - _DarkCutoff < 0.0) discard;
                const float kk = 0.577350259;
                float3 pp = col.zxy * kk;
                float3 cr3 = col.zxy * kk - pp.zxy;
                float h = _Hue * 6.28318548;
                float cs = cos(h), sn = sin(h);
                float3 rgb = col.xyz * cs + cr3 * sn;
                rgb = dot(float3(kk, kk, kk), col.xyz) * kk * (1.0 - cs) + rgb;
                rgb = saturate(pulse * rgb);
                return float4(rgb * i.color.xyz, col.w * i.color.w);
            }
            ENDCG
        }
    }
}
