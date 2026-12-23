__declspec(dllimport) int HostAdd(int a,int b,int c,int d,int e,int f);
__declspec(dllimport) void HostLog(const char *s);
static int counter = 5;
int *volatile counterPointer = &counter;
volatile float scale = 2.5f;
__declspec(dllexport) int Add(int a, int b) { return a + b; }
__declspec(dllexport) int Counter(void) { return ++*counterPointer; }
__declspec(dllexport) int Scale(int v) { return (int)(v * scale); }
__declspec(dllexport) int CallHost(int x) { HostLog("hello from ARM"); return HostAdd(x, 2, 3, 4, 5, 6) + 1; }
int _fltused = 0;
int __stdcall DllMain(void *h, unsigned reason, void *r) { return 1; }
