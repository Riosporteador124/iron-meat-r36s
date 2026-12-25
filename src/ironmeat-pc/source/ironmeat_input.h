#ifndef IRONMEAT_INPUT_H
#define IRONMEAT_INPUT_H

#include <stdint.h>

#define IRONMEAT_PADS 4

typedef struct {
    uint32_t buttons;
    int32_t connected;
    float axes[8]; /* LX, LY, RX, RZ, HAT_X, HAT_Y, LTRIG, RTRIG */
} IronMeatPad;

void ironmeat_input_snapshot(IronMeatPad pads[IRONMEAT_PADS]);

#endif
