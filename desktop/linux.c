#include <X11/Xlib.h>
#include <X11/Xutil.h>
#include <X11/keysym.h>
#include <X11/Xatom.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <png.h>

static Display *keys;
static int failed;
static int report(Display *d,XErrorEvent *event) { failed = 1; return 0; }

void gn_release(void) {
    if (keys) XCloseDisplay(keys);
    keys = NULL;
}

int gn_bind(void) {
    keys = XOpenDisplay(NULL);
    if (!keys) return 0;
    int code = XKeysymToKeycode(keys,XK_F9);
    if (!code) { gn_release(); return 0; }
    int locks[] = {0,LockMask,Mod2Mask,LockMask|Mod2Mask};
    failed = 0;
    XErrorHandler previous = XSetErrorHandler(report);
    for (int i=0;i<4;i++) XGrabKey(keys,code,ControlMask|ShiftMask|locks[i],
        DefaultRootWindow(keys),False,GrabModeAsync,GrabModeAsync);
    XSync(keys,False);
    XSetErrorHandler(previous);
    if (failed) gn_release();
    return keys != NULL;
}

int gn_pressed(void) {
    int pressed = 0;
    while (keys && XPending(keys)) {
        XEvent event;
        XNextEvent(keys,&event);
        if (event.type == KeyPress) pressed = 1;
    }
    return pressed;
}

// Capture the visible area only. Never substitute the desktop for a missing window.
int gn_capture(const char *file, int full, char *title, int size) {
    Display *d = XOpenDisplay(NULL);
    if (!d) return 0;
    Window root = DefaultRootWindow(d), window = root;
    int x=0,y=0,ok=0;
    int w = DisplayWidth(d,DefaultScreen(d)), h = DisplayHeight(d,DefaultScreen(d));
    if (!full) {
        Atom type;
        int format;
        unsigned long n, remaining;
        unsigned char *data = NULL;
        if (XGetWindowProperty(d,root,XInternAtom(d,"_NET_ACTIVE_WINDOW",False),0,1,
                False,XA_WINDOW,&type,&format,&n,&remaining,&data) == Success && data && n)
            window = *(Window*)data;
        if (data) XFree(data);
        if (!window || window == root) {
            int revert;
            XGetInputFocus(d,&window,&revert);
            if (window == None || window == PointerRoot || window == root) goto done;
        }
        Window child;
        XWindowAttributes attr;
        if (!XGetWindowAttributes(d,window,&attr) || attr.map_state != IsViewable ||
            !XTranslateCoordinates(d,window,root,0,0,&x,&y,&child)) goto done;
        int right = x+attr.width, bottom = y+attr.height;
        if (x<0) x=0;
        if (y<0) y=0;
        w = (right<w ? right:w)-x;
        h = (bottom<h ? bottom:h)-y;
        char *name = NULL;
        if (XFetchName(d,window,&name) && name) { snprintf(title,size,"%s",name); XFree(name); }
    }
    if (w<=0 || h<=0 || (uint64_t)w*h>80000000) goto done;
    XImage *img = XGetImage(d,root,x,y,w,h,AllPlanes,ZPixmap);
    if (!img) goto done;
    unsigned char *rgb = malloc((size_t)w*h*3);
    if (rgb) {
        unsigned long masks[] = {img->red_mask,img->green_mask,img->blue_mask};
        unsigned char *p = rgb;
        for (int row=0;row<h;row++) for (int col=0;col<w;col++) {
            unsigned long pixel = XGetPixel(img,col,row);
            for (int k=0;k<3;k++) *p++ = masks[k] ? (pixel & masks[k])*255UL/masks[k] : 0;
        }
        png_image output = {0};
        output.version = PNG_IMAGE_VERSION;
        output.width = w; output.height = h; output.format = PNG_FORMAT_RGB;
        ok = png_image_write_to_file(&output,file,0,rgb,0,NULL);
        png_image_free(&output);
        free(rgb);
    }
    XDestroyImage(img);
done:
    XCloseDisplay(d);
    return ok;
}
