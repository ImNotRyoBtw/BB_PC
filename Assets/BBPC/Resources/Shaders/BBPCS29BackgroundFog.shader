// Transcripcion automatica (scratch mist.py) del GLSL GLES3 de "TapMusic/S29/Full Background Fog", shader propio del bundle win_animation "corrosion" de S29 (UnityPy: compressedBlob lz4 + m_ParsedForm.m_State).
// Estado original: Blend SrcAlpha OneMinusSrcAlpha, ZTest LEqual, ZWrite Off, Cull Off.
Shader "BBPC/S29BackgroundFog" {
Properties {
 [PerRendererData] _MainTex ("Main", 2D) = "white" { }
 _Color ("Color", Color) = (1,1,1,1)
 [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
 [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
 _TintColor ("Tint", Color) = (0.19,0.015,0.27,1)
 _BaseOpacity ("BaseOpacity", Range(0,1)) = 0.08
 _CloudOpacity ("CloudOpacity", Range(0,2)) = 1.4
 _EdgeFeather ("EdgeFeather", Range(0.001,0.25)) = 0.05
 _Fade ("Fade", Range(0,1)) = 0
}
SubShader {
 Tags { "CanUseSpriteAtlas" = "False" "IGNOREPROJECTOR" = "true" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
 Blend SrcAlpha OneMinusSrcAlpha
 ZWrite Off
 Cull Off
 Pass {
  CGPROGRAM
  #pragma target 3.5
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _TintColor; float _BaseOpacity, _CloudOpacity, _EdgeFeather, _Fade;
  fixed4 _Color;
  CBUFFER_START(UnityPerDrawSprite) fixed4 _RendererColor; fixed2 _Flip; float _EnableExternalAlpha; CBUFFER_END // como UnitySprites.cginc: lo rellena el SpriteRenderer en cada draw
  struct appdata { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 clip : SV_POSITION; fixed4 col : COLOR0; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.clip = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, float4(v.pos.xy * _Flip.xy, v.pos.z, 1.0))); o.col = v.col * _Color * _RendererColor; o.uv = v.uv; return o; }
  float4 frag(v2f i) : SV_Target
  {
   float4 o;
   float4 u_xlat0 = 0;
   float4 u_xlat16_0 = 0;
   float4 u_xlat1 = 0;
   float4 u_xlat16_1 = 0;
   float4 u_xlat2 = 0;
   float4 u_xlat16_2 = 0;
   float3 u_xlat3 = 0;
   float2 u_xlat6 = 0;
   float u_xlat9 = 0;
   u_xlat0 = _Time.yyyy * float4(0.0120000001, 0.00800000038, 0.00720000034, 0.00480000023);
   u_xlat6.xy = i.uv.xy * float2(2.29999995, 2.29999995) + (-u_xlat0.zw);
   u_xlat0.xy = i.uv.xy * float2(1.39999998, 1.39999998) + u_xlat0.xy;
   u_xlat0.xy = frac(u_xlat0.xy);
   u_xlat16_1 = tex2D(_MainTex, u_xlat0.xy);
   u_xlat0.xy = u_xlat6.xy + float2(0.370000005, 0.370000005);
   u_xlat0.xy = frac(u_xlat0.xy);
   u_xlat16_0 = tex2D(_MainTex, u_xlat0.xy);
   u_xlat0.x = dot(u_xlat16_0.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat0.x = u_xlat16_0.w * u_xlat0.x;
   u_xlat3.x = dot(u_xlat16_1.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat0.x = u_xlat3.x * u_xlat16_1.w + u_xlat0.x;
   u_xlat1 = i.uv.yxxy * float4(1.0, -1.0, -1.0, 1.0) + float4(0.0, 1.0, 1.0, 0.0);
   u_xlat2 = _Time.yyyy * float4(0.00960000046, 0.0064000003, 0.00539999967, 0.00360000017);
   u_xlat3.xy = u_xlat1.xy * float2(2.0999999, 1.79999995) + (-u_xlat2.xy);
   u_xlat1.xy = u_xlat1.zw * float2(2.4000001, 2.70000005) + u_xlat2.zw;
   u_xlat1.xy = u_xlat1.xy + float2(0.140000001, 0.709999979);
   u_xlat1.xy = frac(u_xlat1.xy);
   u_xlat16_1 = tex2D(_MainTex, u_xlat1.xy);
   u_xlat3.xy = u_xlat3.xy + float2(0.529999971, 0.170000002);
   u_xlat3.xy = frac(u_xlat3.xy);
   u_xlat16_2 = tex2D(_MainTex, u_xlat3.xy);
   u_xlat3.x = dot(u_xlat16_2.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat0.x = u_xlat3.x * u_xlat16_2.w + u_xlat0.x;
   u_xlat3.x = dot(u_xlat16_1.xyz, float3(0.333299994, 0.333299994, 0.333299994));
   u_xlat0.x = u_xlat3.x * u_xlat16_1.w + u_xlat0.x;
   u_xlat0.xy = u_xlat0.xx * float2(0.25, 0.5);
   u_xlat0.xy = clamp(u_xlat0.xy, 0.0, 1.0);
   u_xlat0.xy = u_xlat0.xy * float2(0.550000012, 0.550000012) + float2(0.239999995, 0.699999988);
   u_xlat0.x = _CloudOpacity * u_xlat0.x + _BaseOpacity;
   u_xlat0.x = clamp(u_xlat0.x, 0.0, 1.0);
   u_xlat3.xyz = u_xlat0.yyy * _TintColor.xyz;
   o.xyz = u_xlat3.xyz * i.col.xyz;
   u_xlat3.xy = (-i.uv.xy) + float2(1.0, 1.0);
   u_xlat3.xy = min(u_xlat3.xy, i.uv.xy);
   u_xlat9 = max(_EdgeFeather, 0.00100000005);
   u_xlat9 = float(1.0) / u_xlat9;
   u_xlat3.xy = (u_xlat9).xx * u_xlat3.xy;
   u_xlat3.xy = clamp(u_xlat3.xy, 0.0, 1.0);
   u_xlat1.xy = u_xlat3.xy * float2(-2.0, -2.0) + float2(3.0, 3.0);
   u_xlat3.xy = u_xlat3.xy * u_xlat3.xy;
   u_xlat3.xy = u_xlat3.xy * u_xlat1.xy;
   u_xlat0.x = u_xlat3.x * u_xlat0.x;
   u_xlat0.x = u_xlat3.y * u_xlat0.x;
   u_xlat3.x = _Fade;
   u_xlat3.x = clamp(u_xlat3.x, 0.0, 1.0);
   u_xlat0.x = u_xlat3.x * u_xlat0.x;
   u_xlat0.x = u_xlat0.x * _TintColor.w;
   u_xlat0.x = u_xlat0.x * i.col.w;
   o.w = u_xlat0.x;
   return o;
  }
  ENDCG
 }
}
}
