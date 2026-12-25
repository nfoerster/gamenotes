#import <AppKit/AppKit.h>
#import <AVFoundation/AVFoundation.h>
#import <Carbon/Carbon.h>

static EventHotKeyRef key;
static EventHandlerRef handler;
static int pressed;
static OSStatus onKey(EventHandlerCallRef next, EventRef event, void *unused) {
    EventHotKeyID id;
    if (GetEventParameter(event,kEventParamDirectObject,typeEventHotKeyID,NULL,
                          sizeof(id),NULL,&id) == noErr && id.signature == 'GmNt') {
        pressed = 1;
        return noErr;
    }
    return eventNotHandledErr;
}

int gn_bind(void) {
    EventTypeSpec type = {kEventClassKeyboard, kEventHotKeyPressed};
    EventHotKeyID id = {'GmNt',1};
    pressed = 0;
    if (!handler && InstallApplicationEventHandler(onKey,1,&type,NULL,&handler) != noErr) return 0;
    return RegisterEventHotKey(kVK_F9,controlKey | shiftKey,id,GetApplicationEventTarget(),0,&key) == noErr;
}
int gn_pressed(void) { int value = pressed; pressed = 0; return value; }
void gn_release(void) { if (key) UnregisterEventHotKey(key); key = NULL; }

int gn_allow_screen(void) {
    return CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess();
}

// Called only on the capture worker, leaving the UI free to handle the permission prompt.
int gn_allow_mic(void) {
    AVAuthorizationStatus status = [AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeAudio];
    if (status != AVAuthorizationStatusNotDetermined) return status == AVAuthorizationStatusAuthorized;
    dispatch_semaphore_t done = dispatch_semaphore_create(0);
    __block BOOL granted = NO;
    [AVCaptureDevice requestAccessForMediaType:AVMediaTypeAudio completionHandler:^(BOOL ok) {
        granted = ok;
        dispatch_semaphore_signal(done);
    }];
    return dispatch_semaphore_wait(done,dispatch_time(DISPATCH_TIME_NOW,60LL*NSEC_PER_SEC)) == 0 && granted;
}

int gn_window(char *buf,int size) {
    @autoreleasepool {
        NSArray *items = CFBridgingRelease(CGWindowListCopyWindowInfo(
            kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID));
        for (NSDictionary *item in items) {
            if ([item[(__bridge NSString*)kCGWindowLayer] intValue] != 0) continue;
            NSString *owner = item[(__bridge NSString*)kCGWindowOwnerName];
            NSString *title = item[(__bridge NSString*)kCGWindowName];
            snprintf(buf,size,"%s", (title.length ? title : owner).UTF8String ?: "Active window");
            return [item[(__bridge NSString*)kCGWindowNumber] intValue];
        }
    }
    return 0;
}
