// MacTools loader for MDRG (macOS, Mono). Injected with DYLD_INSERT_LIBRARIES.
// Interposes dlsym: when Unity resolves mono_jit_init_version we wrap it, and right after the
// root domain is created we load MacTools.dll and call MacTools.Loader.Init().
#include <dlfcn.h>
#include <string.h>
#include <stdio.h>
#include <stdlib.h>
#define DYLD_INTERPOSE(_r,_o) __attribute__((used)) static struct{const void*r;const void*o;} _interpose_##_o \
  __attribute__((section("__DATA,__interpose"))) = {(const void*)(unsigned long)&_r,(const void*)(unsigned long)&_o};

typedef void* (*jit_init_t)(const char*, const char*);
static jit_init_t real_jit_init; static void* mono_handle;
#define MONO(fn, ret, ...) typedef ret (*fn##_t)(__VA_ARGS__); fn##_t fn = (fn##_t)dlsym(mono_handle, #fn)

static void logmsg(const char* m){ fprintf(stderr,"[MacTools loader] %s\n",m); }

static void* my_jit_init(const char* name, const char* ver){
  void* domain = real_jit_init(name, ver);
  const char* path = getenv("MACTOOLS_DLL");
  if(!path){ logmsg("MACTOOLS_DLL not set"); return domain; }
  MONO(mono_domain_assembly_open, void*, void*, const char*);
  MONO(mono_assembly_get_image, void*, void*);
  MONO(mono_class_from_name, void*, void*, const char*, const char*);
  MONO(mono_class_get_method_from_name, void*, void*, const char*, int);
  MONO(mono_runtime_invoke, void*, void*, void*, void**, void**);
  MONO(mono_object_to_string, void*, void*, void**);
  MONO(mono_string_to_utf8, char*, void*);
  void* asmb = mono_domain_assembly_open(domain, path);
  if(!asmb){ logmsg("cannot open MacTools.dll"); return domain; }
  void* img = mono_assembly_get_image(asmb);
  void* klass = mono_class_from_name(img, "MacTools", "Loader");
  void* meth = klass ? mono_class_get_method_from_name(klass, "Init", 0) : NULL;
  if(!meth){ logmsg("MacTools.Loader.Init not found"); return domain; }
  void* exc = NULL;
  mono_runtime_invoke(meth, NULL, NULL, &exc);
  if(exc){ void* e2=NULL; void* s = mono_object_to_string(exc,&e2); if(s){ char* c=mono_string_to_utf8(s); logmsg(c);} }
  else logmsg("MacTools.Loader.Init OK");
  return domain;
}

void* my_dlsym(void* handle, const char* symbol){
  void* r = dlsym(handle, symbol);
  if(symbol && r && !real_jit_init && strcmp(symbol,"mono_jit_init_version")==0){
    real_jit_init = (jit_init_t)r; mono_handle = handle;
    logmsg("hooked mono_jit_init_version");
    return (void*)my_jit_init;
  }
  return r;
}
DYLD_INTERPOSE(my_dlsym, dlsym)
