#pragma once

#include <cstddef>
#include <cstdint>

void openAudio(unsigned sampleRate);
void closeAudio();
std::size_t writeAudio(const std::int16_t* samples, std::size_t frames);
