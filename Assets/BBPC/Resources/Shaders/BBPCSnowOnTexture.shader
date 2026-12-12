// Transcripcion literal de "Custom/SnowOnTexture" (bundle de stage snow_challenge: EZzl/lw9j/OqKW; GLES3 hw_tier00 extraido con UnityPy: Shader.export() y m_ParsedForm.m_State).
// Estado: Blend One OneMinusSrcAlpha (rtBlend0 src=1 dst=10), ZTest Always, ZWrite Off, Cull Off, Queue Transparent.
// Vertice: posicion MVP, uv*_MainTex_ST, color de vertice. Fragmento: 60 capas de copos (hash con fract/dot), acumulado -> smoothstep(acc/_EDGE) * tex*vertexColor / _EDGE.
// _LAYERS_START/_LAYERS_END son int en el original (uniform int).
Shader "BBPC/SnowOnTexture" {
Properties {
 _MainTex ("Texture", 2D) = "white" { }
 _TimeScale ("Time Scale", Float) = 1.0
 _LAYERS_START ("START LAYERS", Float) = 0.0
 _LAYERS_END ("END LAYERS", Float) = 15.0
 _DEPTH ("DEPTH", Float) = 0.5
 _WIDTH ("WIDTH", Float) = 0.5
 _SPEED ("SPEED", Float) = 0.5
 _EDGE ("EDGE", Range(0, 0.5)) = 0.5
}
SubShader {
 Tags { "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Pass {
  Blend One OneMinusSrcAlpha
  ZTest Always
  ZWrite Off
  Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  float4 _MainTex_ST;
  sampler2D _MainTex;
  float _TimeScale, _LAYERS_START, _LAYERS_END, _DEPTH, _WIDTH, _SPEED, _EDGE;
  struct appdata { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR0; };
  v2f vert(appdata v)
  {
   v2f o;
   o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
   o.col = v.col;
   o.clip = UnityObjectToClipPos(v.pos);
   return o;
  }
  float4 frag(v2f i) : SV_Target
  {
   float2 uv = i.uv;
   float tt = _Time.y * _TimeScale;
   float s5 = sin(tt * 0.100000001);
   float w10 = _WIDTH * 0.5;
   float t0 = tt * (-_SPEED);
   int iEnd = (int)_LAYERS_END;
   int iStart = (int)_LAYERS_START;
   float acc = 0.0;
   [loop] for (int n = 0; n < 60; n++)
   {
    int li = n + iStart;
    if (li >= iEnd) break;
    float L = (float)li;
    float d = L * _DEPTH;
    float k = L * _DEPTH + 1.0;
    float a7 = k * uv.y;
    float f = frac(L * 7.23891687);
    f = _WIDTH * f - w10;
    float2 p7 = float2(d, d) * float2(0.0299999993, 0.0199999996) + float2(1.0, 1.0);
    float2 u3xy = float2(t0 / p7.x, f * a7);
    float2 u2 = uv.yx * k + u3xy;
    float2 fl = floor(u2.yx);
    float fz = floor(L + 31.1889992);
    float3 h = float3(fl.x, fl.y, fz) * 9.99999975e-06 + float3(0.0, 0.0, 0.188999176);
    float2 u4 = h.xy + float2(31415.9004, 31415.9004);
    float d16 = dot(float3(13.323122, 23.5112, 21.7112293), h);
    float d2w = dot(float3(21.1212006, 28.7311993, 11.9312), h);
    float r3x = frac(d16);
    float r3y = frac(d2w);
    float r3z = frac(u2.y);
    float r3w = frac(u2.x);
    float2 q = frac(u4 / float2(r3x, r3y));
    float2 u13 = float2(r3z, r3w) - 0.5;
    float2 u8 = q * 0.899999976 + u13;
    u8 = u8 + float2(-0.449999988, -0.449999988);
    float2 g = frac(u2 * 10.0);
    g = g * 2.0 - 1.0;
    g = abs(g) * 0.00999999978 + abs(u8);
    float a16 = -g.y + g.x;
    float a17 = g.y + g.x;
    a16 = max(a16, a17);
    float g2x = max(g.y, g.x);
    float v11y = a16 * 0.600000024 + g2x;
    float v11x = -s5 * 5.0 + L;
    v11x = v11x - 5.0;
    v11y = v11y - 0.00999999978;
    v11x = abs(v11x) * 0.5;
    v11x = min(v11x, 1.0);
    v11x = v11x * 0.0500000007 + 0.00499999989;
    float m2 = v11x * -2.0;
    v11x = -v11x + v11y;
    float sx = clamp((1.0 / m2) * v11x, 0.0, 1.0);
    float s16 = sx * -2.0 + 3.0;
    sx = sx * sx;
    sx = sx * s16;
    acc = sx * (q.x / p7.y) + acc;
   }
   float4 c = tex2D(_MainTex, uv) * i.col;
   float e = clamp((1.0 / _EDGE) * acc, 0.0, 1.0);
   float e2 = e * -2.0 + 3.0;
   e = e * e * e2;
   c = c * e;
   c = c / _EDGE;
   return c;
  }
  ENDCG
 }
}
}
