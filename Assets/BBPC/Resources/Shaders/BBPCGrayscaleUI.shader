// UIEffect (Coffee.UIEffects) EffectMode=Grayscale sobre RawImage (iconos de seccion de AdvProgressSlider sin alcanzar): rgb = lerp(rgb, luminancia, 1). UI/Default + stencil.
Shader "BBPC/UIGrayscale" {
Properties {
 [PerRendererData] _MainTex ("Texture", 2D) = "white" { }
 _Color ("Tint", Color) = (1,1,1,1)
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
  Blend SrcAlpha OneMinusSrcAlpha
  ColorMask [_ColorMask]
  ZWrite Off
  Cull Off
  Lighting Off
  ZTest [unity_GUIZTestMode]
  CGPROGRAM
  #pragma vertex vert
  #pragma fragment frag
  #include "UnityCG.cginc"
  sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;
  struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
  v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color * _Color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
  fixed4 frag(v2f i) : SV_Target { fixed4 c = tex2D(_MainTex, i.uv) * i.color; fixed g = dot(c.rgb, fixed3(0.299, 0.587, 0.114)); c.rgb = fixed3(g, g, g); return c; }
  ENDCG
 }
}
}
