// Transcripcion automatica (scratch mist.py) del GLSL GLES3 de "TapMusic/S29/Spreading Attack Mist", shader propio del bundle win_animation "corrosion" de S29 (UnityPy: compressedBlob lz4 + m_ParsedForm.m_State).
// Estado original: Blend SrcAlpha OneMinusSrcAlpha, ZTest LEqual, ZWrite Off, Cull Off.
Shader "BBPC/S29SpreadingMist" {
Properties {
 _MainTex ("Main", 2D) = "white" { }
 _TintColor ("Tint", Color) = (0.13,0.003,0.21,1)
 _Fade ("Fade", Range(0,1)) = 0
 _Front ("Front", Float) = -0.1
 _Trail ("Trail", Float) = -0.25
 _Density ("Density", Float) = 1.45
 _Accumulation ("Accumulation", Float) = 0.3
 _Gather ("Gather", Range(0,1)) = 0
 _Flow ("Flow", Float) = 0
 _Stir ("Stir", Float) = 0
 _Center ("Center", Float) = 0.738375
 _BodyRegion ("BodyRegion", Vector) = (0.738375,0.5,0.12,0.25)
 _BodyFeather ("BodyFeather", Vector) = (0.06875,0.125,0,0)
}
SubShader {
 Tags { "IGNOREPROJECTOR" = "true" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Blend SrcAlpha OneMinusSrcAlpha
 ZWrite Off
 Cull Off
 Pass {
  CGPROGRAM
  #pragma target 3.5
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _TintColor, _BodyRegion; float _Fade, _Front, _Trail, _Density, _Accumulation, _Gather, _Flow, _Stir;
  struct appdata { float4 pos : POSITION; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.pos.xyz, 1.0))); o.uv = v.uv; return o; }
  float4 frag(v2f i) : SV_Target
  {
   float4 o;
   float u_xlat0 = 0;
   float4 u_xlat1 = 0;
   float4 u_xlat2 = 0;
   float4 u_xlat16_2 = 0;
   float4 u_xlat3 = 0;
   float4 u_xlat16_3 = 0;
   float4 u_xlat4 = 0;
   float4 u_xlat5 = 0;
   float4 u_xlat6 = 0;
   float3 u_xlat7 = 0;
   float u_xlat8 = 0;
   float u_xlat10 = 0;
   float u_xlat11 = 0;
   float2 u_xlat14 = 0;
   float2 u_xlat15 = 0;
   float2 u_xlat16 = 0;
   float2 u_xlat18 = 0;
   float u_xlat21 = 0;
   float u_xlat23 = 0;
   u_xlat0 = _Gather;
   u_xlat0 = clamp(u_xlat0, 0.0, 1.0);
   u_xlat7.x = u_xlat0 * -2.0 + 3.0;
   u_xlat0 = u_xlat0 * u_xlat0;
   u_xlat0 = u_xlat0 * u_xlat7.x;
   u_xlat7.x = _BodyRegion.y + -0.5;
   u_xlat1.yw = (u_xlat0).xx * u_xlat7.xx;
   u_xlat1.x = float(0.0);
   u_xlat1.z = float(0.0);
   u_xlat1 = (-u_xlat1) + i.uv.xyxy;
   u_xlat7.xy = u_xlat1.wz * float2(23.0, 17.0);
   u_xlat7.z = _Stir * 2.0 + u_xlat7.y;
   u_xlat14.xy = cos(u_xlat7.yz);
   u_xlat7.x = sin((-u_xlat7.x));
   u_xlat2.yw = (-u_xlat14.xx) + u_xlat14.yy;
   u_xlat3 = float4(_Stir, _Stir, _Flow, _Flow) * float4(3.33333325, 2.4000001, 0.109999999, 0.0250000004);
   u_xlat14.x = u_xlat1.w * 23.0 + u_xlat3.y;
   u_xlat14.x = sin(u_xlat14.x);
   u_xlat2.xz = u_xlat7.xx + u_xlat14.xx;
   u_xlat3.x = u_xlat3.x;
   u_xlat3.x = clamp(u_xlat3.x, 0.0, 1.0);
   u_xlat7.x = u_xlat3.x * -2.0 + 3.0;
   u_xlat14.x = u_xlat3.x * u_xlat3.x;
   u_xlat7.x = u_xlat14.x * u_xlat7.x;
   u_xlat2 = u_xlat7.xxxx * u_xlat2;
   u_xlat1 = u_xlat2.xyxy * float4(0.0120000001, 0.0179999992, 0.0120000001, 0.0179999992) + u_xlat1;
   u_xlat7.xy = u_xlat2.zw * float2(0.00600000005, 0.00899999961) + i.uv.xy;
   u_xlat7.xy = u_xlat7.xy + (-_BodyRegion.xy);
   u_xlat2.xy = u_xlat1.zw * float2(43.0, 29.0);
   u_xlat2.xy = (-(float2(_Flow, _Flow)).xx) * float2(0.0659999996, 0.0150000006) + u_xlat2.xy;
   u_xlat2.xy = u_xlat2.xy + float2(0.709999979, 0.709999979);
   u_xlat16.xy = floor(u_xlat2.xy);
   u_xlat3.xy = u_xlat16.xy + float2(1.0, 1.0);
   u_xlat3.xy = u_xlat3.xy * float2(0.103100002, 0.103);
   u_xlat3.xy = frac(u_xlat3.xy);
   u_xlat4.xy = u_xlat3.yx + float2(33.3300018, 33.3300018);
   u_xlat21 = dot(u_xlat3.xy, u_xlat4.xy);
   u_xlat3.xy = (u_xlat21).xx + u_xlat3.xy;
   u_xlat21 = u_xlat3.y + u_xlat3.x;
   u_xlat21 = u_xlat3.x * u_xlat21;
   u_xlat21 = frac(u_xlat21);
   u_xlat4 = u_xlat16.yxyx + float4(0.0, 1.0, 1.0, 0.0);
   u_xlat2.zw = u_xlat16.xy * float2(0.103100002, 0.103);
   u_xlat2 = frac(u_xlat2);
   u_xlat4 = u_xlat4 * float4(0.103, 0.103100002, 0.103, 0.103100002);
   u_xlat4 = frac(u_xlat4);
   u_xlat5 = u_xlat4 + float4(33.3300018, 33.3300018, 33.3300018, 33.3300018);
   u_xlat3.x = dot(u_xlat4.wz, u_xlat5.zw);
   u_xlat10 = dot(u_xlat4.yx, u_xlat5.xy);
   u_xlat4.xy = (u_xlat10).xx + u_xlat4.yx;
   u_xlat3.xy = u_xlat3.xx + u_xlat4.wz;
   u_xlat10 = u_xlat3.y + u_xlat3.x;
   u_xlat3.x = u_xlat3.x * u_xlat10;
   u_xlat3.x = frac(u_xlat3.x);
   u_xlat21 = u_xlat21 + (-u_xlat3.x);
   u_xlat18.xy = u_xlat2.xy * u_xlat2.xy;
   u_xlat2.xy = (-u_xlat2.xy) * float2(2.0, 2.0) + float2(3.0, 3.0);
   u_xlat2.xy = u_xlat2.xy * u_xlat18.xy;
   u_xlat21 = u_xlat2.x * u_xlat21 + u_xlat3.x;
   u_xlat3.x = u_xlat4.y + u_xlat4.x;
   u_xlat3.x = u_xlat4.x * u_xlat3.x;
   u_xlat3.x = frac(u_xlat3.x);
   u_xlat4.xy = u_xlat2.wz + float2(33.3300018, 33.3300018);
   u_xlat10 = dot(u_xlat2.zw, u_xlat4.xy);
   u_xlat16.xy = u_xlat2.zw + (u_xlat10).xx;
   u_xlat23 = u_xlat16.y + u_xlat16.x;
   u_xlat16.x = u_xlat16.x * u_xlat23;
   u_xlat16.x = frac(u_xlat16.x);
   u_xlat23 = (-u_xlat16.x) + u_xlat3.x;
   u_xlat2.x = u_xlat2.x * u_xlat23 + u_xlat16.x;
   u_xlat21 = u_xlat21 + (-u_xlat2.x);
   u_xlat21 = u_xlat2.y * u_xlat21 + u_xlat2.x;
   u_xlat21 = u_xlat21 * 0.349999994;
   u_xlat2 = (float4(_Flow, _Flow, _Flow, _Flow)).xxxx * float4(0.0604999997, 0.0137500009, 0.131999999, 0.0300000012);
   u_xlat1.xy = u_xlat1.xy * float2(22.0, 14.0) + (-u_xlat2.zw);
   u_xlat2.xy = u_xlat1.zw * float2(5.30000019, 2.4000001) + (-u_xlat2.xy);
   u_xlat2.xy = u_xlat2.xy + float2(0.370000005, 0.370000005);
   u_xlat2.xy = frac(u_xlat2.xy);
   u_xlat16_2 = tex2D(_MainTex, u_xlat2.xy);
   u_xlat3.xy = floor(u_xlat1.xy);
   u_xlat1.xy = frac(u_xlat1.xy);
   u_xlat4.xy = u_xlat3.xy + float2(1.0, 1.0);
   u_xlat4.xy = u_xlat4.xy * float2(0.103100002, 0.103);
   u_xlat4.xy = frac(u_xlat4.xy);
   u_xlat18.xy = u_xlat4.yx + float2(33.3300018, 33.3300018);
   u_xlat18.x = dot(u_xlat4.xy, u_xlat18.xy);
   u_xlat4.xy = u_xlat18.xx + u_xlat4.xy;
   u_xlat11 = u_xlat4.y + u_xlat4.x;
   u_xlat4.x = u_xlat4.x * u_xlat11;
   u_xlat5 = u_xlat3.yxyx + float4(0.0, 1.0, 1.0, 0.0);
   u_xlat3.xy = u_xlat3.xy * float2(0.103100002, 0.103);
   u_xlat3.xy = frac(u_xlat3.xy);
   u_xlat5 = u_xlat5 * float4(0.103, 0.103100002, 0.103, 0.103100002);
   u_xlat5 = frac(u_xlat5);
   u_xlat6 = u_xlat5 + float4(33.3300018, 33.3300018, 33.3300018, 33.3300018);
   u_xlat11 = dot(u_xlat5.wz, u_xlat6.zw);
   u_xlat18.x = dot(u_xlat5.yx, u_xlat6.xy);
   u_xlat18.xy = u_xlat18.xx + u_xlat5.yx;
   u_xlat5.xy = (u_xlat11).xx + u_xlat5.wz;
   u_xlat11 = u_xlat5.y + u_xlat5.x;
   u_xlat4.y = u_xlat5.x * u_xlat11;
   u_xlat4.xy = frac(u_xlat4.xy);
   u_xlat4.x = (-u_xlat4.y) + u_xlat4.x;
   u_xlat5.xy = u_xlat1.xy * u_xlat1.xy;
   u_xlat1.xy = (-u_xlat1.xy) * float2(2.0, 2.0) + float2(3.0, 3.0);
   u_xlat1.xy = u_xlat1.xy * u_xlat5.xy;
   u_xlat4.x = u_xlat1.x * u_xlat4.x + u_xlat4.y;
   u_xlat11 = u_xlat18.y + u_xlat18.x;
   u_xlat11 = u_xlat18.x * u_xlat11;
   u_xlat11 = frac(u_xlat11);
   u_xlat18.xy = u_xlat3.yx + float2(33.3300018, 33.3300018);
   u_xlat18.x = dot(u_xlat3.xy, u_xlat18.xy);
   u_xlat3.xy = u_xlat3.xy + u_xlat18.xx;
   u_xlat10 = u_xlat3.y + u_xlat3.x;
   u_xlat3.x = u_xlat3.x * u_xlat10;
   u_xlat3.x = frac(u_xlat3.x);
   u_xlat10 = (-u_xlat3.x) + u_xlat11;
   u_xlat1.x = u_xlat1.x * u_xlat10 + u_xlat3.x;
   u_xlat3.x = (-u_xlat1.x) + u_xlat4.x;
   u_xlat1.x = u_xlat1.y * u_xlat3.x + u_xlat1.x;
   u_xlat21 = u_xlat1.x * 0.649999976 + u_xlat21;
   u_xlat1.xy = u_xlat1.zw * float2(3.0999999, 1.70000005) + (-u_xlat3.zw);
   u_xlat15.x = u_xlat1.w + -0.5;
   u_xlat15.x = abs(u_xlat15.x) + -0.200000003;
   u_xlat15.x = u_xlat15.x * 3.33333325;
   u_xlat15.x = clamp(u_xlat15.x, 0.0, 1.0);
   u_xlat1.xy = frac(u_xlat1.xy);
   u_xlat16_3 = tex2D(_MainTex, u_xlat1.xy);
   u_xlat1.x = dot(u_xlat16_3.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat1.x = u_xlat16_3.w * u_xlat1.x;
   u_xlat8 = dot(u_xlat16_2.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat8 = u_xlat16_2.w * u_xlat8;
   u_xlat8 = u_xlat8 * 0.349999994;
   u_xlat1.x = u_xlat1.x * 0.649999976 + u_xlat8;
   u_xlat1.x = clamp(u_xlat1.x, 0.0, 1.0);
   u_xlat8 = u_xlat1.x * 2.5;
   u_xlat8 = min(u_xlat8, 1.0);
   u_xlat8 = sqrt(u_xlat8);
   u_xlat8 = u_xlat8 * 0.400000006 + 0.180000007;
   u_xlat8 = u_xlat21 * 0.319999993 + u_xlat8;
   u_xlat21 = u_xlat21 * u_xlat21;
   u_xlat21 = u_xlat21 * 0.159999996 + 0.0250000004;
   u_xlat8 = u_xlat8 * _Density;
   u_xlat8 = u_xlat8 * _Accumulation;
   u_xlat2.xy = _BodyRegion.zw * float2(1.04999995, 1.35000002);
   u_xlat7.xy = u_xlat7.xy / u_xlat2.xy;
   u_xlat7.x = dot(u_xlat7.xy, u_xlat7.xy);
   u_xlat7.x = u_xlat7.x * -1.37056029;
   u_xlat7.x = exp2(u_xlat7.x);
   u_xlat2.xy = i.uv.xy * float2(11.1111107, 10.0);
   u_xlat2.xy = u_xlat2.xy;
   u_xlat2.xy = clamp(u_xlat2.xy, 0.0, 1.0);
   u_xlat16.xy = u_xlat2.xy * float2(-2.0, -2.0) + float2(3.0, 3.0);
   u_xlat2.xy = u_xlat2.xy * u_xlat2.xy;
   u_xlat2.xy = u_xlat2.xy * u_xlat16.xy;
   u_xlat16.xy = i.uv.xy + float2(-0.910000026, -0.899999976);
   u_xlat16.xy = u_xlat16.xy * float2(11.1111145, 9.99999809);
   u_xlat16.xy = clamp(u_xlat16.xy, 0.0, 1.0);
   u_xlat3.xy = u_xlat16.xy * float2(-2.0, -2.0) + float2(3.0, 3.0);
   u_xlat16.xy = u_xlat16.xy * u_xlat16.xy;
   u_xlat16.xy = (-u_xlat3.xy) * u_xlat16.xy + float2(1.0, 1.0);
   u_xlat2.xy = u_xlat16.xy * u_xlat2.xy;
   u_xlat7.x = u_xlat7.x * u_xlat2.y;
   u_xlat14.x = u_xlat15.x * -2.0 + 3.0;
   u_xlat15.x = u_xlat15.x * u_xlat15.x;
   u_xlat7.y = (-u_xlat14.x) * u_xlat15.x + 1.0;
   u_xlat7.xy = u_xlat2.xx * u_xlat7.xy;
   u_xlat15.x = u_xlat1.x + -0.25;
   u_xlat1.x = u_xlat1.x + u_xlat1.x;
   u_xlat1.x = min(u_xlat1.x, 1.0);
   u_xlat1.x = sqrt(u_xlat1.x);
   u_xlat21 = u_xlat1.x * 0.119999997 + u_xlat21;
   u_xlat2.xyz = (u_xlat21).xxx * float3(0.649999976, 0.300000012, 1.0) + _TintColor.xyz;
   u_xlat21 = i.uv.y * 25.0 + _Flow;
   u_xlat21 = sin(u_xlat21);
   u_xlat21 = u_xlat21 * 0.0179999992;
   u_xlat21 = u_xlat15.x * 0.180000007 + u_xlat21;
   u_xlat1.x = u_xlat21 + i.uv.x;
   u_xlat21 = u_xlat21 * 0.349999994 + i.uv.x;
   u_xlat15.xy = float2(_Front, _Trail) + float2(-0.0900000036, -0.159999996);
   u_xlat1.x = (-u_xlat15.x) + u_xlat1.x;
   u_xlat21 = u_xlat21 + (-u_xlat15.y);
   u_xlat21 = u_xlat21 * 2.94117641;
   u_xlat21 = clamp(u_xlat21, 0.0, 1.0);
   u_xlat1.x = u_xlat1.x * 7.69230795;
   u_xlat1.x = clamp(u_xlat1.x, 0.0, 1.0);
   u_xlat15.x = u_xlat1.x * -2.0 + 3.0;
   u_xlat1.x = u_xlat1.x * u_xlat1.x;
   u_xlat1.x = (-u_xlat15.x) * u_xlat1.x + 1.0;
   u_xlat14.x = u_xlat7.y * u_xlat1.x;
   u_xlat15.x = u_xlat21 * -2.0 + 3.0;
   u_xlat21 = u_xlat21 * u_xlat21;
   u_xlat21 = u_xlat21 * u_xlat15.x;
   u_xlat14.x = u_xlat21 * u_xlat14.x;
   u_xlat7.x = u_xlat7.x * u_xlat1.x + (-u_xlat14.x);
   u_xlat0 = u_xlat0 * u_xlat7.x + u_xlat14.x;
   u_xlat0 = u_xlat0 * u_xlat8;
   u_xlat0 = u_xlat0 * -2.01977301;
   u_xlat0 = exp2(u_xlat0);
   u_xlat0 = (-u_xlat0) + 1.0;
   u_xlat0 = u_xlat0 * _Fade;
   u_xlat2.w = u_xlat0 * _TintColor.w;
   u_xlat2.w = clamp(u_xlat2.w, 0.0, 1.0);
   o = u_xlat2;
   return o;
  }
  ENDCG
 }
}
}
