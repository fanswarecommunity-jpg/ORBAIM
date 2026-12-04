using ORBAIM.Core;

namespace ORBAIM.Training;

public readonly record struct AdsFrameOutput(
    bool IsAiming,
    float BlendFactor,
    float EffectiveSensitivityMultiplier,
    float EffectiveFovMultiplier);

/// <summary>
/// Frame-rate independent Aim Down Sights (ADS) state machine supporting Hold and Toggle
/// activation modes, smooth FOV zoom transitions, and proportional sensitivity scaling.
/// </summary>
public sealed class AdsController
{
    public bool IsAiming { get; private set; }
    public float BlendFactor { get; private set; }

    public void Reset()
    {
        IsAiming = false;
        BlendFactor = 0f;
    }

    public AdsFrameOutput Update(float dtSeconds, AdsSettings settings, bool inputDown, bool inputJustPressed)
    {
        float dt = Math.Clamp(dtSeconds, 0f, 0.1f);

        if (!settings.Enabled)
        {
            IsAiming = false;
        }
        else if (settings.Mode == AdsActivationMode.Toggle)
        {
            if (inputJustPressed)
                IsAiming = !IsAiming;
        }
        else
        {
            IsAiming = inputDown;
        }

        float target = IsAiming ? 1f : 0f;
        float speed = Math.Clamp(settings.TransitionSpeed, 2f, 45f);
        if (dt <= 0f)
        {
            BlendFactor = target;
        }
        else
        {
            float alpha = 1f - MathF.Exp(-speed * dt);
            BlendFactor += (target - BlendFactor) * alpha;
            if (MathF.Abs(target - BlendFactor) < 0.001f)
                BlendFactor = target;
        }

        float targetSensMult = Math.Clamp(settings.SensitivityMultiplier, 0.10f, 2.0f);
        float targetFovMult = Math.Clamp(settings.FovMultiplier, 0.35f, 1.0f);

        float effSens = 1f + (targetSensMult - 1f) * BlendFactor;
        float effFov = 1f + (targetFovMult - 1f) * BlendFactor;

        return new AdsFrameOutput(IsAiming, BlendFactor, effSens, effFov);
    }

    public static float ComputeEffectiveFov(float baseFovDegrees, AdsFrameOutput state)
    {
        float baseClamped = Math.Clamp(baseFovDegrees, 60f, 125f);
        return Math.Clamp(baseClamped * state.EffectiveFovMultiplier, 30f, 125f);
    }
}
