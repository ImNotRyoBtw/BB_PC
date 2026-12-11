// Particulas de stage/rol (RecoveredStageParticles). Cubre Mobile/Particles/{Additive,Alpha Blended} (tex * vertex), Legacy Particles/Alpha Blended (2*vertex*_TintColor*tex)
// y Particles/Standard Unlit (tex * vertex * _Color). Mezcla via _SrcBlend/_DstBlend y multiplicador _Mul/_Tint fijados desde el material original.
Shader "BBPC/StageParticle" {
Properties {
 _MainTex ("Particle Texture", 2D) = "white" { }
 _Tint ("Tint", Color) = (1,1,1,1)
 _Mul ("Multiplier", Float) = 1
 [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
 [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
}
SubShader {
 Tags { "QUEUE" = "Transparent" "IGNOREPROJECTOR" = "true" "RenderType" = "Transparent" "PreviewType" = "Plane" }
 Pass {
  Blend [_SrcBlend] [_DstBlend]
  ColorMask RGB
  ZWrite Off
  Cull Off
  Lighting Off
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Tint; float _Mul;
  struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
  fixed4 frag(v2f i) : SV_Target { return _Mul * i.color * _Tint * tex2D(_MainTex, i.uv); }
  ENDCG
 }
}
}
