//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// 容器格式、校验或加解密失败时抛出的异常。
    /// </summary>
    public class SaveContainerException : Exception
    {
        public SaveContainerException()
        {
        }

        public SaveContainerException(string message)
            : base(message)
        {
        }

        public SaveContainerException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
