// Legacy Shaders/Particles/Additive (Blend SrcAlpha One, 2 * vertex * _TintColor * tex) + propiedades de stencil de UI/Default.
// Necesario porque UIParticle (Coffee) es MaskableGraphic: el Mask del viewport de la lista recorta via StencilMaterial, que exige estas propiedades.
Shader "BBPC/ParticleAdditiveUI" {
Properties {
 _TintColor ("Tint Color", Color) = (0.5,0.5,0.5,0.5)
 _MainTex ("Particle Texture", 2D) = "white" { }
 _StencilComp ("Stencil Comparison", Float) = 8
 _Stencil ("Stencil ID", Float) = 0
 _StencilOp ("Stencil Operation", Float) = 0
 _StencilWriteMask ("Stencil Write Mask", Float) = 255
 _StencilReadMask ("Stencil Read Mask", Float) = 255
 _ColorMask ("Color Mask", Float) = 15
}
SubShader {
 Tags { "QUEUE" = "Transparent" "IGNOREPROJECTOR" = "true" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "true" }
 Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
 Pass {
  Blend SrcAlpha One
  ColorMask [_ColorMask]
  ZWrite Off
  Cull Off
  Lighting Off
  ZTest [unity_GUIZTestMode]
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _MainTex_ST; fixed4 _TintColor;
  struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
  fixed4 frag(v2f i) : SV_Target { return 2.0 * i.color * _TintColor * tex2D(_MainTex, i.uv); }
  ENDCG
 }
}
}
