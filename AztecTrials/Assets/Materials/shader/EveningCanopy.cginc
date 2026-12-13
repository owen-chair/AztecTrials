#ifndef AZTEC_EVENING_CANOPY
#define AZTEC_EVENING_CANOPY

sampler2D _EveningCanopy;
float4 _CanopyMapST, _CanopyHeight;

// Eight view captures, centred on +Z and every 45 degrees around it.
// The boundaries have slope tan(22.5 degrees). The broadleaf slices
// use the snapped axis too, while the other cards face the eye smoothly.
float CanopyView(float2 view, out float2 axis)
{
    if (dot(view,view) < 1e-10) view = float2(0,1);
    float2 a = abs(view);
    float2 sector = sign(view) * step(a.yx * 0.41421356, a);
    float heading = sector.y < 0 ? 4 - sector.x : sector.x * (2 - sector.y);
    axis = sector * (1 - 0.29289322 * abs(sector.x * sector.y));
    return heading < 0 ? heading + 8 : heading;
}

float3 CanopyRight(float2 view)
{
    float d = dot(view,view);
    return d > 1e-10 ? float3(view.y,0,-view.x) * rsqrt(max(d,1e-10)) : float3(1,0,0);
}

// The four channels are ordered blocker elevations along the same bundle of sun rays.
// Project in float: the temple is more than a kilometre from the scene origin.
float3 CanopyCoordinates(float3 world)
{
    float2 projected = world.xz - world.y * _CanopyHeight.zw;
    // Apply the penumbra bias and scale once before interpolating to the leaves.
    return float3(projected * _CanopyMapST.xy + _CanopyMapST.zw, (world.y - _CanopyHeight.x + 2.4) * .38);
}

half CanopySunlight(float3 coord)
{
    half4 depths = tex2D(_EveningCanopy, coord.xy);
    half4 above = (half)coord.z - depths * (half)(_CanopyHeight.y * .38);
    // Zero is an unobstructed ray, even below the mapped elevation range.
    return dot(max(saturate(1.h-255.h*depths),saturate(above)), half4(.25h,.25h,.25h,.25h));
}

half3 EveningLeafLight(half towardSun, half upward, half visible)
{
    half sky = saturate(.56h + .44h * upward);
    half3 ambient = lerp(half3(.25h,.32h,.32h), half3(.43h,.54h,.57h), sky);
    half front = saturate(.14h + .86h * towardSun);
    half transmitted = .20h * saturate(-towardSun);
    return ambient + half3(2.67h,1.68h,.85h) * (front*(.64h+.36h*front) + transmitted + .14h) * visible;
}

#endif
