// The shared fight, as the Mac app calls it. See core/Engine.cs.
#include <stdint.h>

int crab_open(const char *home, double usualSize);
int crab_size(int wide, int tall);
const uint32_t *crab_frame(double seconds);
void crab_hold(int isHeld, int isOnBattery);
void crab_new_round(void);
void crab_set(const char *what, double number, const char *text);
double crab_number(const char *what);
void crab_text(const char *what, char *into, int room);
int crab_models(char *into, int room);
void crab_close(void);
