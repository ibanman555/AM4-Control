/* Read-only AM4-Edit accessibility inventory. No input simulation or AX writes. */
#import <Foundation/Foundation.h>
#import <AppKit/AppKit.h>
#import <ApplicationServices/ApplicationServices.h>
#include <stdio.h>
static NSUInteger visited=0;
static BOOL truncated=NO;
static NSTimeInterval deadline;
static void emit(NSDictionary *d) {
    NSData *data=[NSJSONSerialization dataWithJSONObject:d options:0 error:NULL];
    if(data){fwrite(data.bytes,1,data.length,stdout);fputc('\n',stdout);fflush(stdout);}
}
static id attr(AXUIElementRef el, CFStringRef key, AXError *err) {
    CFTypeRef result=NULL;*err=AXUIElementCopyAttributeValue(el,key,&result);
    if(*err!=kAXErrorSuccess){if(result)CFRelease(result);return nil;}
    return result?CFBridgingRelease(result):nil;
}
static id simple(id v){
    if(!v)return nil;
    CFTypeID type=CFGetTypeID((__bridge CFTypeRef)v);
    if(type==CFStringGetTypeID())return [v length]>240?[v substringToIndex:240]:v;
    if(type==CFNumberGetTypeID() || type==CFBooleanGetTypeID())return v;
    return nil;
}
static void walk(AXUIElementRef el,NSString *path,int depth){
    if(visited>=4000||depth>18||[NSDate timeIntervalSinceReferenceDate]>deadline){truncated=YES;return;}
    visited++;
    NSMutableDictionary *row=[@{@"kind":@"element",@"path":path,@"depth":@(depth)} mutableCopy];
    NSMutableDictionary *errors=[NSMutableDictionary dictionary];
    NSArray<NSString *> *keys=@[@"AXRole",@"AXSubrole",@"AXTitle",@"AXDescription",@"AXValue",@"AXIdentifier",@"AXEnabled",@"AXMinValue",@"AXMaxValue",@"AXSelected",@"AXFocused",@"AXMinimized"];
    for(NSString *key in keys){
        if([NSDate timeIntervalSinceReferenceDate]>deadline){truncated=YES;break;}
        AXError err; id v=simple(attr(el,(__bridge CFStringRef)key,&err));if(v)row[key]=v;
        else if(err!=kAXErrorSuccess && err!=kAXErrorAttributeUnsupported && err!=kAXErrorNoValue)errors[key]=@(err);
    }
    CFArrayRef names=NULL;
    if(AXUIElementCopyActionNames(el,&names)==kAXErrorSuccess && names)row[@"actions"]=CFBridgingRelease(names);else if(names)CFRelease(names);
    CFArrayRef attrs=NULL;
    if(AXUIElementCopyAttributeNames(el,&attrs)==kAXErrorSuccess && attrs)row[@"attributes"]=CFBridgingRelease(attrs);else if(attrs)CFRelease(attrs);
    Boolean settable=false;AXError setErr=AXUIElementIsAttributeSettable(el,kAXValueAttribute,&settable);
    row[@"AXValueSettable"]=setErr==kAXErrorSuccess?@(settable):[NSNull null];
    if(errors.count)row[@"errors"]=errors;
    CFIndex count=0;AXError childErr=AXUIElementGetAttributeValueCount(el,kAXChildrenAttribute,&count);
    row[@"childCount"]=@(childErr==kAXErrorSuccess?count:0);if(childErr!=kAXErrorSuccess)row[@"childStatus"]=@(childErr);
    emit(row);
    if(childErr!=kAXErrorSuccess||count<=0)return;
    CFArrayRef children=NULL;CFIndex take=MIN(count,300);if(take<count)truncated=YES;
    AXError result=AXUIElementCopyAttributeValues(el,kAXChildrenAttribute,0,take,&children);
    if(result!=kAXErrorSuccess||!children){emit(@{@"kind":@"children_error",@"path":path,@"status":@(result)});if(children)CFRelease(children);return;}
    for(CFIndex i=0;i<CFArrayGetCount(children);i++){
        if(visited>=4000||[NSDate timeIntervalSinceReferenceDate]>deadline){truncated=YES;break;}
        CFTypeRef child=CFArrayGetValueAtIndex(children,i);
        if(child && CFGetTypeID(child)==AXUIElementGetTypeID())walk((AXUIElementRef)child,[path stringByAppendingFormat:@"/%ld",(long)i],depth+1);
    }
    CFRelease(children);
}
int main(int argc,const char **argv){@autoreleasepool{
    (void)argc;(void)argv;
    emit(@{@"kind":@"start",@"version":@"0.1.0",@"mode":@"read-only"});
    if(!AXIsProcessTrusted()){
        emit(@{@"kind":@"error",@"message":@"Accessibility permission required. Authorize Terminal (or the probe if macOS lists it) in System Settings > Privacy & Security > Accessibility. Reopen Terminal if necessary."});
        return 2;
    }
    NSMutableArray<NSRunningApplication *> *matches=[NSMutableArray array];
    for(NSRunningApplication *app in NSWorkspace.sharedWorkspace.runningApplications){
        if((app.localizedName && [app.localizedName caseInsensitiveCompare:@"AM4-Edit"]==NSOrderedSame) || [app.bundleURL.lastPathComponent isEqualToString:@"AM4-Edit.app"])[matches addObject:app];
    }
    if(matches.count!=1){emit(@{@"kind":@"error",@"message":@"Exactly one AM4-Edit app must be running",@"matches":@(matches.count)});return 3;}
    NSRunningApplication *app=matches[0];
    AXUIElementRef root=AXUIElementCreateApplication(app.processIdentifier);
    AXUIElementSetMessagingTimeout(root,0.25);
    emit(@{@"kind":@"app",@"name":app.localizedName?:@"AM4-Edit",@"bundleId":app.bundleIdentifier?:@"unknown",@"version": [[NSBundle bundleWithURL:app.bundleURL] objectForInfoDictionaryKey:@"CFBundleShortVersionString"]?:@"unknown"});
    AXError err;id windows=attr(root,kAXWindowsAttribute,&err);
    if(![windows isKindOfClass:[NSArray class]]||![windows count]){emit(@{@"kind":@"error",@"message":@"No accessible AM4-Edit windows",@"status":@(err)});CFRelease(root);return 4;}
    deadline=[NSDate timeIntervalSinceReferenceDate]+35;
    NSUInteger i=0;for(id window in windows){CFTypeRef w=(__bridge CFTypeRef)window;if(CFGetTypeID(w)==AXUIElementGetTypeID())walk((AXUIElementRef)w,[NSString stringWithFormat:@"window/%lu",(unsigned long)i++],0);}
    emit(@{@"kind":@"finish",@"elements":@(visited),@"truncated":@(truncated)});
    CFRelease(root);return 0;
}}
