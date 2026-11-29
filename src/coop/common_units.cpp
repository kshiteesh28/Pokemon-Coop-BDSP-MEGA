// Pieces of src/common this module needs, without the rest of that folder
// (memory/string.cpp etc. aren't used here). nn_malloc / nn_free come from the
// game's own malloc/free, looked up at runtime.
#include "memory/nn_allocator.cpp"
