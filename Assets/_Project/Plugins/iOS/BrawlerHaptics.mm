#import <UIKit/UIKit.h>

// Short ticks from the phone's haptic engine. Strength 0..1.
extern "C" void BrawlerHapticPrepare();

static UIImpactFeedbackGenerator *lightTick;
static UIImpactFeedbackGenerator *heavyTick;

extern "C" void BrawlerHapticPrepare()
{
    if (lightTick == nil)
    {
        lightTick = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
        heavyTick = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
    }
    [lightTick prepare];
    [heavyTick prepare];
}

extern "C" void BrawlerHaptic(bool heavy, float strength)
{
    if (lightTick == nil) BrawlerHapticPrepare();
    UIImpactFeedbackGenerator *tick = heavy ? heavyTick : lightTick;
    [tick impactOccurredWithIntensity:strength];
    [tick prepare];
}
