Shader "DnD/UI/Parchment Surface"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Shape", 2D) = "white" {}
        _PaperTex ("Parchment Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _PaperMean ("Texture Mean (sRGB)", Vector) = (.919,.861,.761,1)
        _TextureStrength ("Texture Strength", Range(0,2)) = 1.15
        _TileSize ("Texture Size In UI Units", Float) = 512
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Parchment"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float2 paperUV : TEXCOORD1;
                half4 mask : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            sampler2D _PaperTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _PaperMean;
            float4 _ClipRect;
            float _TextureStrength;
            float _TileSize;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.paperUV = v.vertex.xy / max(_TileSize, 1.0);
                o.color = v.color * _Color;

                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - rect.xy - rect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Mirrored repetition makes all tile boundaries continuous,
                // without stretching the texture on tall or wide panels.
                float2 paperUV = abs(frac(i.paperUV * .5) * 2 - 1);
                float3 paper = tex2D(_PaperTex, paperUV).rgb;
                float3 mean = _PaperMean.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    mean = GammaToLinearSpace(mean);
                #endif
                float reference = max(dot(mean, float3(.2126,.7152,.0722)), .001);
                float relative = dot(paper, float3(.2126,.7152,.0722)) / reference;
                float grain = clamp(1 + (relative - 1) * _TextureStrength, .8, 1.16);

                // Keep Image.color as the base color; the paper texture
                // contributes only paper detail, avoiding a second yellow tint.
                fixed4 color = (tex2D(_MainTex, i.texcoord) + _TextureSampleAdd) * i.color;
                color.rgb = saturate(color.rgb * grain);
                #ifdef UNITY_UI_CLIP_RECT
                    half2 mask = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                    color.a *= mask.x * mask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
    Fallback "UI/Default"
}
