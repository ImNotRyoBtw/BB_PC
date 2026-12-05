// Transcripcion literal de "Unlit/Blooming2D" (bundles android_entry_effect_* / Akage; GLES3 hw_tier00 extraido con UnityPy: Shader.export() y m_ParsedForm.m_State).
// Pass 0: contorno "bloom" (Blend One One, ZTest Always, ZWrite Off, Cull Off): vertice extruido por _Extrude y offsets de pantalla inversos (matriz VP*ObjectToWorld, _MainTex_TexelSize, _ScreenParams);
//   fragmento: 49 muestras de alfa (1 + 16 angulos x 3 radios), suma * 0.0303030312 -> (rgb = suma*_BloomingColor.rgb, a = suma).
// Pass 1: sprite normal (Blend One OneMinusSrcAlpha): rgb = (tex.rgb*vertexColor.rgb + _Color.rgb) * (tex.a*vertexColor.a), a = tex.a*vertexColor.a.
// Nota GLSL: hlslcc_mtx4x4X[i] = columna i de la matriz HLSL.
Shader "BBPC/Blooming2D" {
Properties {
 _MainTex ("Texture", 2D) = "white" { }
 _Color ("Add Color", Color) = (0.5,0.5,0.5,1)
 _BloomingColor ("Blooming Color", Color) = (1,0,0,1)
 _Scale ("Scale", Float) = 0.699999988079071
 _Extrude ("Extrude", Range(1, 1.2)) = 1.0499999523162842
}
SubShader {
 LOD 100
 Tags { "IGNOREPROJECTOR" = "true" "PreviewType" = "Plane" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Pass {
  Blend One One
  ZTest Always
  ZWrite Off
  Cull Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  float4 _MainTex_TexelSize;
  float4 _MainTex_ST;
  float _Scale;
  float _Extrude;
  float4 _BloomingColor;
  sampler2D _MainTex;
  struct appdata { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; };
  float4 Col(float4x4 m, int i) { return float4(m[0][i], m[1][i], m[2][i], m[3][i]); }
  v2f vert(appdata v)
  {
   v2f o;
   float4x4 O = unity_ObjectToWorld; float4x4 VP = UNITY_MATRIX_VP;
   float4 O0 = Col(O,0), O1 = Col(O,1), O2 = Col(O,2), O3 = Col(O,3);
   float4 V0 = Col(VP,0), V1 = Col(VP,1), V2 = Col(VP,2), V3 = Col(VP,3);
   float4 u0; float2 u6;
   u0.xy = O0.yy * V1.yx;
   u0.xy = V0.yx * O0.xx + u0.xy;
   u0.xy = V2.yx * O0.zz + u0.xy;
   u0.xy = V3.yx * O0.ww + u0.xy;
   u6.xy = O1.yy * V1.yx;
   u6.xy = V0.yx * O1.xx + u6.xy;
   u6.xy = V2.yx * O1.zz + u6.xy;
   u0.zw = V3.yx * O1.ww + u6.xy;
   u0 = u0 * _MainTex_TexelSize.zzww;
   float u1x = u0.w * u0.x;
   u1x = u0.y * u0.z + (-u1x);
   float4 u2 = u0.zwxy * float4(1.0, -1.0, -1.0, 1.0);
   u0.x = 1.0 / u1x;
   u0 = u2 * u0.xxxx;
   float2 u1 = _ScreenParams.zw + float2(-1.0, -1.0);
   u1 = u1 * float2(_Scale, _Scale);
   o.uv1 = u0.xz * u1.xx;
   o.uv2 = u0.yw * u1.yy;
   o.uv0 = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
   float3 p = v.pos.xyz * _Extrude;
   float4 w = Col(O,1) * p.y;
   w = Col(O,0) * p.x + w;
   w = Col(O,2) * p.z + w;
   w = w + Col(O,3);
   float4 c = w.yyyy * V1;
   c = V0 * w.xxxx + c;
   c = V2 * w.zzzz + c;
   o.clip = V3 * w.wwww + c;
   return o;
  }
  float4 frag(v2f i) : SV_Target
  {
   float u3 = tex2Dlod(_MainTex, float4(i.uv0, 0, 0)).w; // sin mips: igual que texture() de GLES
   float u6 = 0.0;
   [loop] while (true)
   {
    if (u6 >= 6.28318548) break;
    float2 u1;
    u1 = sin(u6).xx * i.uv2;
    u1 = cos(u6).xx * i.uv1 + u1;
    u1 = u1 * _Scale.xx;
    float u2 = u3;
    float u5 = 0.333333343;
    [loop] while (true)
    {
     if (1.0 < u5) break;
     float2 u7 = u1 * u5.xx + i.uv0;
     u2 = tex2Dlod(_MainTex, float4(u7, 0, 0)).w + u2;
     u5 = u5 + 0.333333343;
    }
    u3 = u2;
    u6 = u6 + 0.392699093;
   }
   float u0 = u3 * 0.0303030312;
   float4 r;
   r.xyz = u0.xxx * _BloomingColor.xyz;
   r.w = u3 * 0.0303030312;
   return r;
  }
  ENDCG
 }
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
  float4 _Color;
  sampler2D _MainTex;
  struct appdata { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv0 : TEXCOORD0; float4 col : COLOR0; };
  v2f vert(appdata v)
  {
   v2f o;
   o.uv0 = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
   o.col = v.col;
   o.clip = UnityObjectToClipPos(v.pos);
   return o;
  }
  float4 frag(v2f i) : SV_Target
  {
   float4 t = tex2D(_MainTex, i.uv0);
   float a = t.w * i.col.w;
   float4 r; r.w = 1.0;
   r.xyz = t.xyz * i.col.xyz + _Color.xyz;
   return r * a.xxxx;
  }
  ENDCG
 }
}
}
