#ifndef AZTEC_CANYON_WATERLINE_INCLUDED
#define AZTEC_CANYON_WATERLINE_INCLUDED

// Both opaque materials use the same world-space surge. Its phase is continuous across
// individual rocks, cliff tiles, river sections and their LODs.
half2 CanyonSurge(float2 xz, float seconds)
{
    float along = dot(xz,float2(-.55,.39));
    float across = dot(xz,float2(.28,.37));
    return half2(sin(along-seconds*1.92+.67*sin(across-seconds*.76)),
                 sin(across*.86+along*.32-seconds*1.19));
}

half CanyonLapHeight(half impact, half2 surge)
{
    return .044h+.113h*impact+(.081h+.086h*impact)*dot(surge,half2(.67h,.33h));
}

// At the intersection the moving water and the sheet washing up the stone reflect the
// same patch of sky. A wave develops a little trapped air where it presses into a face.
half CanyonAeration(float2 xz, half2 surge, half impact)
{
    half fleck=.5h+.5h*sin(dot(xz,float2(.99,-.58))+.88h*surge.y);
    half breakup=.5h+.5h*sin(dot(xz,float2(3.7,2.3))+2.4h*surge.y);
    return (.12h+.88h*impact)*(.44h+.56h*breakup)*smoothstep(.19h,.88h,
           .43h*surge.x+.23h*surge.y+.32h*fleck+.19h);
}

half3 CanyonContactColor(half air, half2 surge)
{
    half reflection=.5h+.5h*surge.y;
    return lerp(lerp(half3(.139h,.205h,.186h),half3(.216h,.315h,.287h),reflection),
                half3(.46h,.57h,.53h),air);
}

half3 CanyonWetStone(half3 stone, half grain, float2 xz, float height, half impact)
{
    half2 surge=CanyonSurge(xz,_Time.y);
    half lap=CanyonLapHeight(impact,surge);
    half rough=saturate(grain*1.8h);
    half tideMark=.53h+.48h*impact+.24h*sin(dot(xz,float2(.29,-.23)))+.46h*rough;
    half damp=1-smoothstep(.07h,tideMark+.47h,height);
    half air=CanyonAeration(xz,surge,impact);
    half gloss=(1-smoothstep(.07h,.56h,height-lap))*(.54h+.46h*rough);
    half lip=lap+.042h+air*(.13h+.16h*rough);
    half film=1-smoothstep(lip-.06h,lip+.14h,height+(rough-.5h)*.13h);
    half3 contact=CanyonContactColor(air,surge)*(.82h+.30h*rough);
    #ifdef UNITY_COLORSPACE_GAMMA
        stone*=lerp(half3(1,1,1),half3(.49h,.60h,.62h),damp);
        stone+=gloss*half3(.015h,.033h,.036h);
    #else
        stone*=lerp(half3(1,1,1),half3(.21h,.32h,.34h),damp);
        stone+=gloss*half3(.002h,.006h,.007h);
        contact=GammaToLinearSpace(contact);
    #endif
    return lerp(stone,contact,film*(.45h+.23h*air));
}
#endif
