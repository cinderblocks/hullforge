cmake_minimum_required(VERSION 3.20)
project(reference-vhacd CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

add_executable(reference-vhacd main.cpp)
target_include_directories(reference-vhacd PRIVATE third_party)

if (MSVC)
    target_compile_options(reference-vhacd PRIVATE /W4)
else()
    target_compile_options(reference-vhacd PRIVATE -Wall -Wextra)
endif()
