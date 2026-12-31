// The colours behind the window, seen through the panels. The map says for every point how far the light is bent (red, green)
// and how much darker the glass is there (blue); 128 means unchanged. The bright line along the edges has a map of its own:
// mixed into blue it would be cut off at zero next to dark glass, and the edge would look jagged.
sampler2D src : register(s0);
sampler2D map : register(s1);
sampler2D shine : register(s2);
float4 bend : register(c0);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 m = tex2D(map, uv);
    float2 d = (m.rg - 0.50196) * bend.xy;
    float4 a = tex2D(src, uv + d);
    a.r = tex2D(src, uv + d * 1.22).r; // the rim splits the colours a little
    a.b = tex2D(src, uv + d * 0.78).b;
    float l = (m.b - 0.50196) * 2;
    float r = tex2D(shine, uv).r;
    a.rgb += r * (1 - a.rgb) + l * a.rgb;
    return a;
}
