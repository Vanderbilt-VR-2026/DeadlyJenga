#ifndef CANDY_LOOK_GRADE_INCLUDED
#define CANDY_LOOK_GRADE_INCLUDED

// Cheap look grade for the candy ocean, sand and plastic shaders (Quest has no post-processing).
// Applied to the lit colour before fog, so horizons still meet the sky.
// _DJLookGrade is a global set by CandyLookGrade.cs: 1 = on, 0 = off (exact old colour, for A/B).
// Cost when on: about 12 ALU per pixel, no texture reads.
half _DJLookGrade;

// saturation: 1 keeps the dye as it is (plastic blocks are already loud); ocean and sand use a small lift.
half3 CandyLookGrade(half3 color, half saturation)
{
    UNITY_BRANCH if (_DJLookGrade <= 0.0h) return color;

    // Soft shoulder: values above the knee roll toward 1 instead of clipping flat (sun on sand and coat).
    const half knee = 0.80h;
    half3 over = max(color - knee, 0.0h);
    half3 rolled = min(color, knee) + (1.0h - knee) * (1.0h - exp2(over * (-1.4427h / (1.0h - knee))));

    // Optional saturation lift keeps water and sand colours rich after the shoulder.
    half luma = dot(rolled, half3(0.2126h, 0.7152h, 0.0722h));
    half3 graded = max(lerp(luma.xxx, rolled, saturation), 0.0h);
    return lerp(color, graded, _DJLookGrade);
}

#endif
