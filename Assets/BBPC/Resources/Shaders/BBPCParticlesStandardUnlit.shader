// "Particles/Standard Unlit" de Unity reducido a lo que usan los efectos de entrada del APK: modo de color Multiply (_ColorMode 0), _Mode 2/4 con _ALPHABLEND_ON,
// sin emision, distorsion, flipbook ni atenuacion por camara (todo a 0 en sus materiales). El de Unity no entra en la build porque ningun material lo referencia.
// No cubre la atenuacion por profundidad (_SoftParticlesEnabled): necesita textura de profundidad y las camaras del juego no la generan.
Shader "BBPC/ParticlesStandardUnlit" {
Properties {
 _MainTex ("Albedo", 2D) = "white" { }
 _Color ("Color", Color) = (1,1,1,1)
 _SrcBlend ("__src", Float) = 5
 _DstBlend ("__dst", Float) = 10
 _ZWrite ("__zw", Float) = 0
 _Cull ("__cull", Float) = 2
}
SubShader {
 Tags { "QUEUE" = "Transparent" "IGNOREPROJECTOR" = "true" "RenderType" = "Transparent" "PreviewType" = "Plane" }
 Pass {
  Blend [_SrcBlend] [_DstBlend]
  ColorMask RGB
  ZWrite [_ZWrite]
  Cull [_Cull]
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;
  struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
  fixed4 frag(v2f i) : SV_Target { return tex2D(_MainTex, i.uv) * _Color * i.color; }
  ENDCG
 }
}
}
