// VRC Mini Golf: the cup, drawn as a real hole in whatever green is under it (#76).
//
// The cup's art is a flat disc just over the green, the cup's opening. This shader draws on it
// what you would see looking down into a regulation cup: for each pixel it follows the view ray
// into a cylinder of the cup's radius and depth below the disc and shades where the ray meets the
// inside (a light rim fading to a dark wall, and the bottom). One opaque pass, unlit, no textures,
// no lights, no stencil and no depth tricks: it never cuts or touches the green's mesh, batches
// with every other cup, and is safe for Quest and phones. Each eye traces its own ray, so the
// hole has depth in VR.
//
// The disc's mesh carries, in each vertex's first UV, its offset from the cup's centre along the
// cup's own x and z (metres at the mesh's scale), and in its normal and tangent the cup's up and
// x directions; static batching moves those into world space with the mesh, so the trace works
// batched or not, however the hole is turned.
Shader "VRC Mini Golf/Cup Hole"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Radius ("Radius (m, at the mesh's scale)", Float) = 0.054
        _Depth ("Depth (m, at the mesh's scale)", Float) = 0.1016
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Radius;
            float _Depth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 across : TEXCOORD0;   // where on the opening, from the cup's centre (cup's x, z)
                float3 view : TEXCOORD1;     // from the eye to here, in the cup's frame (x, up, z)
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 up = normalize(UnityObjectToWorldNormal(v.normal));
                float3 x = normalize(UnityObjectToWorldDir(v.tangent.xyz));
                float3 z = cross(x, up);
                float3 eyeToHere = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                o.view = float3(dot(eyeToHere, x), dot(eyeToHere, up), dot(eyeToHere, z));
                o.across = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.view);
                float2 p = i.across;
                float2 dxz = d.xz;
                // Where the ray meets the wall (|p + t·d| = radius), and where it meets the bottom.
                float a = max(dot(dxz, dxz), 1e-6);
                float b = dot(p, dxz);
                float c = dot(p, p) - _Radius * _Radius;
                float toWall = (-b + sqrt(max(b * b - a * c, 0))) / a;
                float toBottom = _Depth / max(-d.y, 1e-4);
                float t = min(toWall, toBottom);
                float down = -d.y * t;
                // A light rim in shade, darkening fast down the wall; the bottom a little lighter in the middle.
                float grey = 0.01 + 0.40 * exp(-down * 350) + 0.05 * exp(-down * 60);
                if (toBottom < toWall) grey += 0.008 * saturate(1 - length(p + dxz * t) / _Radius);
                fixed4 col = fixed4(grey * _Color.rgb, 1);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }

    Fallback Off
}
