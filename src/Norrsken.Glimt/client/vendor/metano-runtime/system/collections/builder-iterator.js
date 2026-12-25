import { throwModified } from "./throw-helpers.js";
class BuilderIterator {
  builder;
  version;
  inner;
  constructor(builder, inner) {
    this.builder = builder, this.version = builder._version, this.inner = inner;
  }
  next() {
    return this.builder._version !== this.version && throwModified(), this.inner.next();
  }
}
export {
  BuilderIterator
};
