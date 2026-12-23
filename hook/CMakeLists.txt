cmake_minimum_required(VERSION 3.20)
project(TaskbarMeterHook LANGUAGES CXX)

# Yalnizca Windows 11 x64 (explorer.exe x64)
add_library(TaskbarMeterHook SHARED hook_main.cpp band.cpp)
set_target_properties(TaskbarMeterHook PROPERTIES
    OUTPUT_NAME "TaskbarMeterHook"
    CXX_STANDARD 20
    CXX_STANDARD_REQUIRED YES)
target_compile_definitions(TaskbarMeterHook PRIVATE
    UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN
    WINVER=0x0A00 _WIN32_WINNT=0x0A00)
if(MSVC)
    target_compile_options(TaskbarMeterHook PRIVATE /EHsc /W3 /permissive- /utf-8)
endif()
target_link_libraries(TaskbarMeterHook PRIVATE ole32 oleaut32 runtimeobject user32)
