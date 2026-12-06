// Sprites/Default + recorte por rectangulo en coordenadas de mundo (_ClipRect = xmin,ymin,xmax,ymax). Sustituye a la SpriteMask (stencil) del RoomEnd de WorldBoss,
// que no recortaba en el Player: los SpriteRenderer de los roles con maskInteraction=VisibleInsideMask salian invisibles aunque estuvieran dentro de la mascara.
Shader "BBPC/SpriteClip"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        _ClipRect ("Clip Rect", Vector) = (-100000,-100000,100000,100000)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex ClipVert
            #pragma fragment ClipFrag
            #pragma target 2.0
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            float4 _ClipRect;
            struct v2fc
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float2 wp : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2fc ClipVert(appdata_t IN)
            {
                v2fc OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_OUTPUT(v2fc, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float4 v = UnityFlipSprite(IN.vertex, _Flip);
                OUT.wp = mul(unity_ObjectToWorld, v).xy;
                OUT.vertex = UnityObjectToClipPos(v);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color * _RendererColor;
                #ifdef PIXELSNAP_ON
                OUT.vertex = UnityPixelSnap(OUT.vertex);
                #endif
                return OUT;
            }
            fixed4 ClipFrag(v2fc IN) : SV_Target
            {
                if (IN.wp.x < _ClipRect.x || IN.wp.y < _ClipRect.y || IN.wp.x > _ClipRect.z || IN.wp.y > _ClipRect.w) discard;
                fixed4 c = SampleSpriteTexture(IN.texcoord) * IN.color;
                c.rgb *= c.a;
                return c;
            }
            ENDCG
        }
    }
}
