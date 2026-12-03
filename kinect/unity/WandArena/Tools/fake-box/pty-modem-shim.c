// Lets the Mac player's serial port open the fake box's pseudo-terminal (Tools/fake-box/fake-box.py). INTEGRATOR
// tool, for test runs only: Tools/mac-run.sh --fake-box builds it and starts the player with
// DYLD_INSERT_LIBRARIES=<this dylib>; nothing else ever loads it, and the game's code is not changed for it.
//
// Why: Mono's System.IO.Ports.SerialPort.Open() always sets the DTR and RTS lines (ioctl TIOCMGET / TIOCMSET), and
// a macOS pseudo-terminal has no modem lines: the ioctl fails with ENOTTY, Open() throws "Inappropriate ioctl for
// device", and the game could never talk to the fake box. A USB serial port (the real Mega) has the lines. This
// shim answers exactly those four requests on a terminal that refuses them, as a USB port would (DTR, RTS, CTS,
// DSR and CD on), and passes every other ioctl through unchanged.
//
// Build: clang -arch arm64 -arch x86_64 -dynamiclib -O2 -o pty-modem-shim.dylib pty-modem-shim.c
#include <errno.h>
#include <stdarg.h>
#include <sys/ioctl.h>
#include <unistd.h>

static int modem_bits = TIOCM_DTR | TIOCM_RTS | TIOCM_CTS | TIOCM_DSR | TIOCM_CD;

static int is_modem_request(unsigned long request)
{
    return request == TIOCMGET || request == TIOCMSET || request == TIOCMBIS || request == TIOCMBIC;
}

static int shim_ioctl(int fd, unsigned long request, ...)
{
    va_list ap;
    va_start(ap, request);
    void *arg = va_arg(ap, void *);
    va_end(ap);
    int result = ioctl(fd, request, arg);
    // Only the modem-line requests, and only on a terminal. (isatty is an ioctl itself: test the request first,
    // or every failing ioctl would recurse.)
    if (result != -1 || !is_modem_request(request) || errno != ENOTTY || arg == 0) return result;
    if (!isatty(fd)) { errno = ENOTTY; return -1; }
    switch (request) {
        case TIOCMGET: *(int *)arg = modem_bits; break;
        case TIOCMSET: modem_bits = *(int *)arg; break;
        case TIOCMBIS: modem_bits |= *(int *)arg; break;
        default: modem_bits &= ~*(int *)arg; break;   // TIOCMBIC
    }
    return 0;
}

// dyld's interposing: every image's calls to ioctl() go to shim_ioctl, except this image's own.
__attribute__((used)) static struct { const void *replacement; const void *replacee; } interposers[]
    __attribute__((section("__DATA,__interpose"))) = { { (const void *)shim_ioctl, (const void *)ioctl } };
